/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MusicVault;

/// <summary>
/// The selected navigation destination in Music Vault.
/// </summary>
public enum VaultScreen { Home, Catalog, Playlist, Album, Settings, Database, Scripting, Sheets }

/// <summary>
/// Coordinates Music Vault's catalog, indexing, and playback views.
/// </summary>
public partial class VaultViewModel : ObservableObject, IDisposable
{
    private const int PageSize = 120;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly PlaybackEngine _player = new();
    private CatalogStore _store = null!;
    internal CatalogStore SheetCatalog => _store;
    [ObservableProperty]
    private ILookup<long, SheetSummary>? _sheetLinks;
    private AppSettings _settings = null!;
    private CancellationTokenSource? _pageRequest;
    private CancellationTokenSource? _indexRequest;
    private bool _indexAgain;
    private bool _rescan;
    private long _indexRefreshAt;
    private CatalogView _catalogView;
    private int _page;
    private int _homeRequest;
    private int _playlistRequest;
    private bool _ready;
    private bool _restoringSearch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsSettings), nameof(IsDatabase), nameof(IsScripting), nameof(IsSheets), nameof(ShowQueue), nameof(ShowResults), nameof(IsCollection))]
    [NotifyPropertyChangedFor(nameof(IsCatalog), nameof(ShowSearch), nameof(ShowTrackColumns), nameof(ShowPosition), nameof(PageTitle))]
    private VaultScreen _screen;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _collectionFilter = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _indexStatus = "Choose a folder to start building your library.";
    [ObservableProperty] private bool _isIndexing;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyResults))]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyResults))]
    private bool _hasLoadedResults;

    [ObservableProperty] private bool _isReady;
    [ObservableProperty] private bool _auditScriptTrackChanges;
    [ObservableProperty] private string? _databaseConnectionString;
    [ObservableProperty] private bool _hasPrevious;
    [ObservableProperty] private bool _hasNext;
    [ObservableProperty] private string _pageLabel = "";
    [ObservableProperty] private int _catalogCount;
    [ObservableProperty] private IReadOnlyList<Track> _pinnedSongs = [];
    [ObservableProperty] private IReadOnlyList<Album> _pinnedAlbums = [];
    [ObservableProperty] private IReadOnlyList<Track> _recent = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRecentlyPlayed))]
    private int _recentlyPlayedLimit = AppSettings.DefaultRecentlyPlayedLimit;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyResults))]
    private IReadOnlyList<LibraryEntry> _results = [];
    [ObservableProperty] private IReadOnlyList<Playlist> _playlists = [];
    [ObservableProperty] private IReadOnlyList<MusicFolder> _folders = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageTitle), nameof(CollectionSubtitle), nameof(IsPlaylist))]
    private Playlist? _activePlaylist;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageTitle), nameof(CollectionSubtitle), nameof(CollectionCover))]
    [NotifyPropertyChangedFor(nameof(HasActiveAlbum), nameof(AlbumPinLabel))]
    private Album? _activeAlbum;

    [ObservableProperty] private Track? _playlistCover;

    public bool IsHome => Screen == VaultScreen.Home;

    public bool ShowRecentlyPlayed => RecentlyPlayedLimit > 0;

    public bool IsSettings => Screen == VaultScreen.Settings;

    public bool IsDatabase => Screen == VaultScreen.Database;

    public bool IsScripting => Screen == VaultScreen.Scripting;

    public bool IsSheets => Screen == VaultScreen.Sheets;

    /// <summary>
    /// Gets a value that indicates whether the Now Playing pane is visible. Chord sheets use its space for the reader.
    /// </summary>
    public bool ShowQueue => IsQueueOpen && !IsSheets;

    public bool IsCatalog => Screen == VaultScreen.Catalog;

    public bool ShowSearch => Screen is VaultScreen.Home or VaultScreen.Catalog or VaultScreen.Playlist or VaultScreen.Album;

    public bool IsCollection => Screen is VaultScreen.Playlist or VaultScreen.Album;

    public bool IsPlaylist => Screen == VaultScreen.Playlist && ActivePlaylist is not null;

    public bool HasActiveAlbum => ActiveAlbum is not null;

    public string AlbumPinLabel => ActiveAlbum?.Pinned == true ? "Unpin from home" : "Pin to home";

    public bool ShowResults => IsCatalog || IsCollection;

    public bool ShowEmptyResults => HasLoadedResults && !IsLoading && Results.Count == 0;

    public bool ShowTrackColumns => !IsCatalog || _catalogView != CatalogView.Albums;

    public bool ShowPosition => IsCollection;

    public bool IsAlbumCatalog => _catalogView == CatalogView.Albums;

    public bool IsSongCatalog => _catalogView == CatalogView.Songs;

    public bool IsFavoriteCatalog => _catalogView == CatalogView.Favorites;

    public Track? CollectionCover => ActiveAlbum?.Cover ?? PlaylistCover;

    public string CollectionSubtitle => ActivePlaylist is { } playlist
        ? $"{playlist.TrackCount:N0} tracks" + (playlist.Description.Length > 0 ? $"  ·  {playlist.Description}" : "")
        : ActiveAlbum is { } album ? $"{album.Subtitle}  ·  {album.TrackCount:N0} tracks" : "";

    public string PageTitle => Screen switch
    {
        VaultScreen.Playlist => ActivePlaylist?.Name ?? "Playlist",
        VaultScreen.Album => ActiveAlbum?.Title ?? "Album",
        VaultScreen.Catalog when Search.Length > 0 => "Search results",
        VaultScreen.Catalog when _catalogView == CatalogView.Favorites => "Favorites",
        VaultScreen.Catalog when _catalogView == CatalogView.Albums => "Albums",
        VaultScreen.Catalog => "All songs",
        _ => ""
    };

    internal Task InitializeAsync(AppSettings settings, string? databaseFolder = null) => RunUiAsync(async () =>
    {
        _settings = settings;
        AuditScriptTrackChanges = settings.AuditScriptTrackChanges;
        RecentlyPlayedLimit = settings.RecentlyPlayedLimit = Math.Max(0, settings.RecentlyPlayedLimit);
        ShowNowPlayingArtwork = !settings.HideNowPlayingArtwork;
        ShowSpectrumBackground = settings.ShowSpectrumBackground;
        Volume = double.IsFinite(settings.Volume) ? Math.Clamp(settings.Volume, 0, 1) : 0.7;
        Shuffle = settings.Shuffle;
        Repeat = Enum.IsDefined(settings.Repeat) ? settings.Repeat : RepeatMode.Off;
        var data = databaseFolder ?? settings.ClientSettings?.DocumentsFolder
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Apps", "MusicVault");
        _store = new CatalogStore(Path.Combine(data, "catalog.db"));
        await _store.InitializeAsync(_lifetime.Token);
        DatabaseConnectionString = _store.QueryEditorConnectionString;
        await RefreshFoldersAsync();
        await RefreshPlaylistsAsync();
        await RefreshHomeAsync();
        await RestoreQueueAsync(_lifetime.Token);
        _ready = true;
        IsReady = true;
        RequestIndex(scan: Folders.Count > 0);
    });

    partial void OnAuditScriptTrackChangesChanged(bool value)
    {
        if (_settings is not null)
        {
            _settings.AuditScriptTrackChanges = value;
        }
    }

    partial void OnSearchChanged(string value)
    {
        if (!_ready || !ShowSearch || _restoringSearch || (!IsCatalog && value.Trim().Length == 0))
        {
            return;
        }
        if (!IsCatalog)
        {
            SetDestination(new(VaultScreen.Catalog));
            SetCatalogView(CatalogView.Songs);
        }
        else if (_catalogView == CatalogView.Favorites && value.Trim().Length > 0)
        {
            RememberPage();
            SetCatalogView(CatalogView.Songs);
        }
        OnPropertyChanged(nameof(PageTitle));
        _page = 0;
        _ = RefreshResultsAsync(debounce: true);
    }

    partial void OnCollectionFilterChanged(string value)
    {
        if (_ready && IsCollection && (ActivePlaylist is not null || ActiveAlbum is not null))
        {
            _page = 0;
            _ = RefreshResultsAsync(debounce: true);
        }
    }

    partial void OnPlaylistCoverChanged(Track? value) => OnPropertyChanged(nameof(CollectionCover));

    [RelayCommand]
    private void NavigateHome()
    {
        SetDestination(new(VaultScreen.Home));
        RestoreSearch("");
        if (_ready)
        {
            _ = RefreshHomeAsync();
        }
    }

    [RelayCommand]
    private void NavigateSettings() => SetDestination(new(VaultScreen.Settings));

    [RelayCommand]
    private void NavigateDatabase() => SetDestination(new(VaultScreen.Database));

    [RelayCommand]
    private void NavigateScripting() => SetDestination(new(VaultScreen.Scripting));

    internal void NavigateSheets()
    {
        if (!IsSheets)
        {
            SetDestination(new(VaultScreen.Sheets));
        }
    }

    [RelayCommand]
    private void ShowCatalog(string? kind)
    {
        if (!_ready)
        {
            return;
        }
        var view = kind switch
        {
            "Albums" => CatalogView.Albums,
            "Favorites" => CatalogView.Favorites,
            _ => CatalogView.Songs
        };
        SetDestination(new(VaultScreen.Catalog, view));
        if (view == CatalogView.Favorites)
        {
            RestoreSearch("");
        }
        SetCatalogView(view);
        _ = RefreshResultsAsync();
    }

    [RelayCommand]
    private Task OpenPlaylistAsync(Playlist? playlist) => RunUiAsync(async () =>
    {
        if (playlist is null || !_ready)
        {
            return;
        }
        SetDestination(new(VaultScreen.Playlist, Playlist: playlist));
        ActivePlaylist = playlist;
        var cover = await _store.PageAsync(new(CatalogView.Playlist, "", playlist), 0, 1, _lifetime.Token);
        if (cover is not null && ActivePlaylist?.Id == playlist.Id)
        {
            PlaylistCover = cover.Entries.FirstOrDefault()?.Cover;
            await RefreshResultsAsync();
        }
    });

    [RelayCommand]
    private Task OpenAlbumAsync(Album? album) => RunUiAsync(async () =>
    {
        if (album is null || !_ready)
        {
            return;
        }
        SetDestination(new(VaultScreen.Album, Album: album));
        ActiveAlbum = album;
        await RefreshResultsAsync();
    });

    [RelayCommand]
    private Task ChangePageAsync(string direction)
    {
        if ((direction == "Next" && HasNext) || (direction == "Previous" && HasPrevious))
        {
            _page += direction == "Next" ? 1 : -1;
            return RefreshResultsAsync();
        }
        return Task.CompletedTask;
    }

    private void SetDestination(VaultPage page)
    {
        if (!page.IsSamePage(CurrentPage()))
        {
            RememberPage();
        }
        _pageRequest?.Cancel();
        _page = 0;
        HasLoadedResults = false;
        IsLoading = false;
        Results = [];
        HasPrevious = HasNext = false;
        PageLabel = "";
        ActivePlaylist = null;
        ActiveAlbum = null;
        PlaylistCover = null;
        CollectionFilter = "";
        Screen = page.Screen;
        OnPropertyChanged(nameof(IsPlaylist));
    }

    /// <summary>
    /// Changes the search text without starting a search.
    /// </summary>
    private void RestoreSearch(string search)
    {
        _restoringSearch = true;
        Search = search;
        _restoringSearch = false;
    }

    private void SetCatalogView(CatalogView view)
    {
        _catalogView = view;
        OnPropertyChanged(nameof(ShowTrackColumns));
        OnPropertyChanged(nameof(IsAlbumCatalog));
        OnPropertyChanged(nameof(IsSongCatalog));
        OnPropertyChanged(nameof(IsFavoriteCatalog));
        OnPropertyChanged(nameof(PageTitle));
    }

    private CatalogQuery CurrentQuery() => Screen switch
    {
        VaultScreen.Playlist => new(CatalogView.Playlist, CollectionFilter.Trim(), ActivePlaylist),
        VaultScreen.Album => new(CatalogView.Album, CollectionFilter.Trim(), null, ActiveAlbum),
        _ => new(_catalogView, Search.Trim())
    };

    private async Task RefreshResultsAsync(bool debounce = false)
    {
        if (!ShowResults || !_ready || (IsCollection && ActivePlaylist is null && ActiveAlbum is null))
        {
            return;
        }
        _pageRequest?.Cancel();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _pageRequest = request;
        var token = request.Token;
        var query = CurrentQuery();
        var page = _page;
        IsLoading = true;
        HasLoadedResults = false;
        try
        {
            if (debounce)
            {
                await Task.Delay(220, token)
                    .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            var result = await _store.PageAsync(query, page * PageSize, PageSize, token);
            while (!token.IsCancellationRequested && result is { Entries.Count: 0 } && page > 0)
            {
                result = await _store.PageAsync(query, --page * PageSize, PageSize, token);
            }
            if (result is null || token.IsCancellationRequested)
            {
                return;
            }

            _page = page;
            Results = result.Entries;
            HasPrevious = page > 0;
            HasNext = result.HasNext;
            PageLabel = result.Entries.Count == 0 ? "No matches" :
                $"{page * PageSize + 1:N0}–{page * PageSize + result.Entries.Count:N0}";
            HasLoadedResults = true;
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                ShowError(ex);
            }
        }
        finally
        {
            if (_pageRequest == request)
            {
                _pageRequest = null;
                IsLoading = false;
            }
            request.Dispose();
        }
    }

    partial void OnRecentlyPlayedLimitChanged(int value)
    {
        if (_settings is not null)
        {
            _settings.RecentlyPlayedLimit = value;
        }
        if (_ready)
        {
            _ = RefreshHomeAsync();
        }
    }

    private async Task RefreshHomeAsync()
    {
        var generation = ++_homeRequest;
        await RunUiAsync(async () =>
        {
            var home = await _store.HomeAsync(RecentlyPlayedLimit, _lifetime.Token);
            if (generation == _homeRequest)
            {
                CatalogCount = home.Count;
                PinnedSongs = home.PinnedSongs;
                PinnedAlbums = home.PinnedAlbums;
                Recent = home.Recent;
            }
        });
    }

    private async Task RefreshPlaylistsAsync()
    {
        var generation = ++_playlistRequest;
        var playlists = await _store.PlaylistsAsync(_lifetime.Token);
        if (generation != _playlistRequest)
        {
            return;
        }
        Playlists = playlists;
        if (ActivePlaylist is { } playlist)
        {
            ActivePlaylist = Playlists.FirstOrDefault(p => p.Id == playlist.Id);
            if (ActivePlaylist is { } current)
            {
                var cover = await _store.PageAsync(new(CatalogView.Playlist, "", current), 0, 1, _lifetime.Token);
                if (cover is not null && generation == _playlistRequest && ActivePlaylist?.Id == current.Id)
                {
                    PlaylistCover = cover.Entries.FirstOrDefault()?.Cover;
                }
            }
        }
    }

    private async Task RefreshFoldersAsync() => Folders = await _store.FoldersAsync(_lifetime.Token);

    internal Task AddFolderAsync(string folder) => RunUiAsync(async () =>
    {
        await _store.AddFolderAsync(folder, _lifetime.Token);
        await RefreshFoldersAsync();
        RequestIndex();
    });

    internal Task RemoveFolderAsync(MusicFolder folder) => RunUiAsync(async () =>
    {
        if (IsIndexing)
        {
            return;
        }
        await _store.RemoveFolderAsync(folder.Id, _lifetime.Token);
        await RefreshFoldersAsync();
        await RefreshHomeAsync();
        IndexStatus = Folders.Count == 0 ? "Choose a folder to start building your library." : "Folder removed from the catalog.";
    });

    [RelayCommand]
    private void RescanFolders() => RequestIndex();

    [RelayCommand]
    private void CancelIndex()
    {
        _indexAgain = _rescan = false;
        _indexRequest?.Cancel();
    }

    private void RequestIndex(bool scan = true)
    {
        if (!_ready)
        {
            return;
        }
        _rescan |= scan;
        if (IsIndexing)
        {
            _indexAgain = true;
        }
        else
        {
            _ = RunIndexAsync();
        }
    }

    private async Task RunIndexAsync()
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _indexRequest = request;
        IsIndexing = true;
        var token = request.Token;
        try
        {
            do
            {
                var scan = _rescan;
                _rescan = _indexAgain = false;
                var unreadable = 0;
                _indexRefreshAt = 0;
                if (scan)
                {
                    foreach (var folder in Folders.ToArray())
                    {
                        IndexStatus = $"Finding audio files in {folder.Path}";
                        var progress = CreateIndexProgress(token, count => $"Found {count:N0} audio files in {folder.Path}");
                        var result = await _store.ScanFolderAsync(folder, progress, token);
                        unreadable += result.Unreadable;
                    }
                    await RefreshHomeAsync();
                    if (_page == 0 && !IsLoading)
                    {
                        await RefreshResultsAsync();
                    }
                }
                IndexStatus = "Reading track metadata in the background…";
                await _store.EnrichAsync(CreateIndexProgress(token, count => $"Read metadata for {count:N0} tracks…"), token);
                IndexStatus = unreadable == 0 ? "Library is up to date." : $"Index complete. {unreadable:N0} folders were unavailable.";
                await RefreshHomeAsync();
                await RefreshCurrentTrackAsync();
                if (_page == 0 && !IsLoading)
                {
                    await RefreshResultsAsync();
                }
            } while (_indexAgain && !token.IsCancellationRequested);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            IndexStatus = "Indexing paused. Rescan folders to continue.";
        }
        catch (Exception ex)
        {
            IndexStatus = "Indexing stopped. Rescan folders to retry.";
            ShowError(ex);
        }
        finally
        {
            _indexRequest = null;
            IsIndexing = false;
        }
    }

    private Action<int> CreateIndexProgress(CancellationToken token, Func<int, string> message)
    {
        var progress = new Progress<int>(async count =>
        {
            if (token.IsCancellationRequested || !IsIndexing)
            {
                return;
            }
            IndexStatus = message(count);
            await RefreshHomeAsync();
            if (_page == 0 && !IsLoading && !IsCollection)
            {
                await RefreshResultsAsync();
            }
        });
        return count =>
        {
            var now = Environment.TickCount64;
            if (now - _indexRefreshAt >= 1400 || _indexRefreshAt == 0)
            {
                _indexRefreshAt = now;
                ((IProgress<int>)progress).Report(count);
            }
        };
    }

    internal async Task RunUiAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void ShowError(Exception ex)
    {
        Trace.TraceError("Music Vault: {0}", ex);
        Status = ex.Message;
    }

    public void Dispose()
    {
        IsReady = false;
        _lifetime.Cancel();
        _player.Dispose();
        _lifetime.Dispose();
    }
}
