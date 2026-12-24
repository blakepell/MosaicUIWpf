/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NAudio.Wave;

namespace MusicVault;

/// <summary>
/// A track occurrence in the playback queue.
/// </summary>
public sealed record QueueItem(long Key, Track Track)
{
    // Only set when the whole playlist was loaded into Now Playing.
    internal long? SourcePlaylistId { get; init; }

    public override string ToString() => Track.ToString();
}

public partial class VaultViewModel
{
    private readonly Stack<long> _shuffleHistory = new();
    private readonly List<QueueItem> _shuffleRemaining = [];
    private long _queueKey;
    private long _playIntent;
    private long _transportRequest;
    private bool _seekPending;

    [ObservableProperty] private ObservableCollection<QueueItem> _queue = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentTrack))]
    private QueueItem? _currentQueueItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayIcon), nameof(PlayLabel), nameof(IsSpectrumActive), nameof(IsNowPlayingSpectrumActive))]
    private bool _isPlaying;

    [ObservableProperty] private bool _isOpening;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ElapsedText))]
    private double _elapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationText), nameof(SeekLimit), nameof(CanSeek))]
    private double _duration;

    [ObservableProperty] private double _volume = 0.7;
    [ObservableProperty] private bool _shuffle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RepeatIcon), nameof(RepeatLabel), nameof(RepeatEnabled))]
    private RepeatMode _repeat;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowQueue))]
    private bool _isQueueOpen = true;

    [ObservableProperty] private bool _showNowPlayingArtwork = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSpectrumActive), nameof(IsNowPlayingSpectrumActive))]
    private bool _showSpectrumBackground = true;

    /// <summary>
    /// Gets or sets a value that indicates whether the full-window Now Playing screen covers the library.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSpectrumActive), nameof(IsNowPlayingSpectrumActive))]
    private bool _isNowPlayingOpen;

    // The analyzers capture all system audio, so only the visible one listens, and only while Music Vault is playing.
    public bool IsSpectrumActive => ShowSpectrumBackground && IsPlaying && !IsNowPlayingOpen;

    public bool IsNowPlayingSpectrumActive => ShowSpectrumBackground && IsPlaying && IsNowPlayingOpen;

    public Track? CurrentTrack => CurrentQueueItem?.Track;

    public string PlayIcon => IsPlaying ? "" : "";

    public string PlayLabel => IsPlaying ? "Pause" : "Play";

    public string ElapsedText => AudioTime.Format(Elapsed);

    public string DurationText => AudioTime.Format(Duration);

    public double SeekLimit => Math.Max(0.001, Duration);

    public bool CanSeek => Duration > 0;

    public string RepeatIcon => Repeat == RepeatMode.One ? "" : "";

    public string RepeatLabel => Repeat switch { RepeatMode.All => "Repeat all", RepeatMode.One => "Repeat one", _ => "Repeat off" };

    public bool RepeatEnabled => Repeat != RepeatMode.Off;

    public VaultViewModel() => _player.Finished += PlaybackFinished;

    private async Task RestoreQueueAsync(CancellationToken token)
    {
        var (tracks, currentIndex) = await _store.LoadQueueAsync(token);
        token.ThrowIfCancellationRequested();
        Queue = new(tracks.Select(track => new QueueItem(_queueKey++, track)));
        CurrentQueueItem = currentIndex is int index ? Queue[index] : null;
        Duration = CurrentTrack?.Duration ?? 0;
        ResetShuffle();
    }

    internal void SaveQueueOnExit()
    {
        if (!_ready)
        {
            return;
        }

        CancelIndex();
        try
        {
            var currentIndex = CurrentQueueItem is { } item ? Queue.IndexOf(item) : -1;
            _store.SaveQueue(Queue.Select(entry => entry.Track.Id).ToArray(), currentIndex);
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    partial void OnVolumeChanged(double value)
    {
        _player.SetVolume(value);
        if (_settings is not null)
        {
            _settings.Volume = value;
        }
    }

    partial void OnShowNowPlayingArtworkChanged(bool value)
    {
        if (_settings is not null)
        {
            _settings.HideNowPlayingArtwork = !value;
        }
    }

    partial void OnShowSpectrumBackgroundChanged(bool value)
    {
        if (_settings is not null)
        {
            _settings.ShowSpectrumBackground = value;
        }
    }

    partial void OnRepeatChanged(RepeatMode value)
    {
        if (_settings is not null)
        {
            _settings.Repeat = value;
        }
    }

    partial void OnShuffleChanged(bool value)
    {
        if (_settings is not null)
        {
            _settings.Shuffle = value;
        }
        ResetShuffle();
    }

    [RelayCommand]
    private void CycleRepeat() => Repeat = Repeat switch
    {
        RepeatMode.Off => RepeatMode.All,
        RepeatMode.All => RepeatMode.One,
        _ => RepeatMode.Off
    };

    [RelayCommand]
    private void ToggleQueue() => IsQueueOpen = !IsQueueOpen;

    internal void Tick(bool seeking)
    {
        if (!seeking && !IsOpening && _player.IsPlaying)
        {
            try
            {
                Elapsed = _player.Position;
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PlayEntryAsync(LibraryEntry? entry) => RunUiAsync(async () =>
    {
        if (entry is null || !_ready)
        {
            return;
        }
        if (entry is Track song)
        {
            var playlistId = song.PlaylistEntryId > 0 ? ActivePlaylist?.Id : null;
            if (FindPlaylistItem(Queue, song, playlistId) is { } queued)
            {
                ++_playIntent;
                await SelectAsync(queued);
                return;
            }
            if (Screen == VaultScreen.Album && Results.Contains(entry) && !Queue.Any(item => item.SourcePlaylistId.HasValue))
            {
                await StartCollectionAsync(FullCollectionQuery(), song);
                return;
            }
            await ReplaceQueueAsync([song], song, ++_playIntent, playlistId);
            return;
        }
        await StartCollectionAsync(new(CatalogView.Album, "", null, (Album)entry));
    });

    internal static QueueItem? FindPlaylistItem(IEnumerable<QueueItem> queue, Track song, long? playlistId) =>
        queue.FirstOrDefault(item => item.SourcePlaylistId.HasValue && item.Track.Id == song.Id &&
            (song.PlaylistEntryId == 0 || (item.SourcePlaylistId == playlistId &&
                item.Track.PlaylistEntryId == song.PlaylistEntryId)));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PlayCollectionAsync(string? mode) => RunUiAsync(async () =>
    {
        if (!IsCollection || (ActivePlaylist is null && ActiveAlbum is null))
        {
            return;
        }
        if (mode == "Shuffle")
        {
            Shuffle = true;
        }
        await StartCollectionAsync(FullCollectionQuery());
    });

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PlayPlaylistAsync(Playlist? playlist) => RunUiAsync(async () =>
    {
        if (playlist is not null)
        {
            await StartCollectionAsync(new(CatalogView.Playlist, "", playlist));
        }
    });

    private CatalogQuery FullCollectionQuery() => CurrentQuery() with { Search = "" };

    internal Task PlayFilesAsync(IReadOnlyList<string> paths) => RunUiAsync(async () =>
    {
        if (!_ready)
        {
            return;
        }

        var intent = ++_playIntent;
        var token = _lifetime.Token;
        var tracks = new List<Track>(paths.Count);
        string? firstError = null;
        foreach (var path in paths)
        {
            try
            {
                tracks.Add(await _store.GetOrAddFileTrackAsync(path, token));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                firstError ??= ex.Message;
            }
        }

        if (_playIntent != intent)
        {
            return;
        }
        var items = InsertQueueTracks(tracks, next: true);
        if (items.Length > 0)
        {
            await SelectAsync(items[0]);
        }
        if (_playIntent == intent && firstError is not null)
        {
            Status = firstError;
        }
    });

    private async Task StartCollectionAsync(CatalogQuery query, Track? first = null)
    {
        var intent = ++_playIntent;
        var tracks = await _store.TracksAsync(query, _lifetime.Token);
        await ReplaceQueueAsync(tracks, first, intent, query.Playlist?.Id);
    }

    private async Task ReplaceQueueAsync(IReadOnlyList<Track> tracks, Track? first, long intent, long? playlistId = null)
    {
        if (_playIntent != intent || tracks.Count == 0)
        {
            return;
        }
        var firstIndex = Shuffle && first is null ? Random.Shared.Next(tracks.Count) : 0;
        var startKey = _queueKey;
        _queueKey += tracks.Count;
        var (items, selected) = await Task.Run(() =>
        {
            var items = new ObservableCollection<QueueItem>(tracks.Select((track, index) =>
                new QueueItem(startKey + index, track) { SourcePlaylistId = first is null ? playlistId : null }));
            var selected = first is null ? items[firstIndex] :
                items.FirstOrDefault(item => first.PlaylistEntryId > 0
                    ? item.Track.PlaylistEntryId == first.PlaylistEntryId
                    : item.Track.Id == first.Id) ?? items[firstIndex];
            return (items, selected);
        }, _lifetime.Token);
        if (_playIntent != intent)
        {
            return;
        }
        Queue = items;
        CurrentQueueItem = selected;
        ResetShuffle();
        IsQueueOpen = true;
        await StartAsync(selected, playlistId: playlistId);
    }

    internal Task AddToQueueAsync(LibraryEntry entry, bool next) => AddEntriesToQueueAsync([entry], next);

    internal Task AddEntriesToQueueAsync(IReadOnlyList<LibraryEntry> entries, bool next) => RunUiAsync(async () =>
    {
        var tracks = await ResolveEntriesAsync(entries);
        var items = InsertQueueTracks(tracks, next);
        if (items.Length > 0)
        {
            Status = $"{items.Length:N0} {(items.Length == 1 ? "track" : "tracks")} added to the queue.";
        }
    });

    private QueueItem[] InsertQueueTracks(IReadOnlyList<Track> tracks, bool next)
    {
        var insertion = next && CurrentQueueItem is not null ? Queue.IndexOf(CurrentQueueItem) + 1 : Queue.Count;
        var items = tracks.Select(track => new QueueItem(_queueKey++, track)).ToArray();
        if (items.Length == 0)
        {
            return items;
        }

        if (items.Length > 30)
        {
            // A large album or box set should emit one list change.
            var updated = Queue.ToList();
            updated.InsertRange(insertion, items);
            Queue = new(updated);
        }
        else
        {
            foreach (var item in items)
            {
                Queue.Insert(insertion++, item);
            }
        }
        if (Shuffle)
        {
            if (next)
            {
                _shuffleRemaining.InsertRange(0, items);
            }
            else
            {
                _shuffleRemaining.AddRange(items);
                Random.Shared.Shuffle(CollectionsMarshal.AsSpan(_shuffleRemaining));
            }
        }
        IsQueueOpen = true;
        return items;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PlayQueueItemAsync(QueueItem? item) => RunUiAsync(async () =>
    {
        if (item is not null && Queue.Contains(item))
        {
            ++_playIntent;
            await SelectAsync(item);
        }
    });

    [RelayCommand]
    private Task RemoveFromQueueAsync(QueueItem? item) => RunUiAsync(async () =>
    {
        if (item is null || !Queue.Contains(item))
        {
            return;
        }
        if (CurrentQueueItem == item)
        {
            var index = Queue.IndexOf(item);
            Queue.Remove(item);
            if (Queue.Count > index)
            {
                await SelectAsync(Queue[index], remember: false);
            }
            else
            {
                CurrentQueueItem = null;
                await StopAsync();
            }
        }
        else
        {
            Queue.Remove(item);
        }
        _shuffleRemaining.Remove(item);
    });

    [RelayCommand]
    private Task ClearQueueAsync() => RunUiAsync(async () =>
    {
        ++_playIntent;
        Queue = [];
        CurrentQueueItem = null;
        ResetShuffle();
        await StopAsync();
    });

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task TogglePlayAsync() => RunUiAsync(() => SetPlayingAsync(!_player.IsPlaying));

    internal async Task SetPlayingAsync(bool play)
    {
        if (IsOpening)
        {
            return;
        }
        if (_player.HasSource)
        {
            if (_player.IsPlaying != play)
            {
                _player.TogglePause();
            }
            IsPlaying = _player.IsPlaying;
        }
        else if (play && (CurrentQueueItem ?? Queue.FirstOrDefault()) is { } item)
        {
            await SelectAsync(item);
        }
    }

    internal Task StopPlaybackAsync()
    {
        ++_playIntent;
        return StopAsync();
    }

    internal Task MoveNextAsync() => AdvanceAsync(automatic: false);

    internal Task MoveFirstAsync() => Queue.FirstOrDefault() is { } item ? SelectAsync(item) : Task.CompletedTask;

    internal Task MoveLastAsync() => Queue.LastOrDefault() is { } item ? SelectAsync(item) : Task.CompletedTask;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task NextAsync() => RunUiAsync(MoveNextAsync);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PreviousAsync() => RunUiAsync(() => MovePreviousAsync(restartCurrent: true));

    internal async Task MovePreviousAsync(bool restartCurrent = false)
    {
        if (CurrentQueueItem is not { } current)
        {
            return;
        }
        if (restartCurrent && Elapsed >= 3)
        {
            await SeekAsync(0);
            return;
        }
        if (Shuffle)
        {
            while (_shuffleHistory.TryPop(out var key))
            {
                if (Queue.FirstOrDefault(item => item.Key == key) is not { } previous)
                {
                    continue;
                }
                _shuffleRemaining.Insert(0, current);
                await SelectAsync(previous, remember: false);
                return;
            }
        }
        else
        {
            var index = Queue.IndexOf(current) - 1;
            if (index < 0 && Repeat == RepeatMode.All)
            {
                index = Queue.Count - 1;
            }
            if (index >= 0)
            {
                await SelectAsync(Queue[index]);
                return;
            }
        }
        if (restartCurrent)
        {
            await SeekAsync(0);
        }
    }

    internal Task SeekAsync(double position) => RunUiAsync(async () =>
    {
        if (CurrentQueueItem is not { } item || (IsOpening && !_seekPending)
            || (!_seekPending && !_player.HasSource) || Math.Abs(position - Elapsed) < 0.05)
        {
            return;
        }
        await StartAsync(item, start: position, play: IsPlaying, seeking: true);
    });

    private async void PlaybackFinished(object? sender, StoppedEventArgs e)
    {
        await RunUiAsync(async () =>
        {
            IsPlaying = false;
            if (e.Exception is { } error)
            {
                await StopAsync();
                ShowError(error);
                return;
            }
            await AdvanceAsync(automatic: true);
        });
    }

    private async Task AdvanceAsync(bool automatic)
    {
        if (CurrentQueueItem is not { } current)
        {
            if (Queue.FirstOrDefault() is { } first)
            {
                await SelectAsync(first);
            }
            return;
        }
        if (automatic && Repeat == RepeatMode.One)
        {
            await StartAsync(current);
            return;
        }

        QueueItem? next;
        if (Shuffle)
        {
            if (_shuffleRemaining.Count == 0 && Repeat == RepeatMode.All)
            {
                FillShuffleBag();
                if (_shuffleRemaining.Count == 0 && Queue.Count == 1)
                {
                    _shuffleRemaining.Add(current);
                }
            }
            next = _shuffleRemaining.FirstOrDefault();
        }
        else
        {
            var index = Queue.IndexOf(current) + 1;
            next = index < Queue.Count ? Queue[index] : Repeat == RepeatMode.All ? Queue.FirstOrDefault() : null;
        }
        if (next is not null)
        {
            await SelectAsync(next);
        }
        else if (automatic)
        {
            await StopAsync(retainElapsed: true);
        }
    }

    private async Task SelectAsync(QueueItem item, bool remember = true)
    {
        if (Shuffle && remember && CurrentQueueItem is { } old && old != item)
        {
            _shuffleHistory.Push(old.Key);
        }
        _shuffleRemaining.Remove(item);
        CurrentQueueItem = item;
        await StartAsync(item);
    }

    private async Task StartAsync(QueueItem item, double start = 0, bool play = true, bool seeking = false,
        long? playlistId = null)
    {
        var request = ++_transportRequest;
        _seekPending = seeking;
        IsOpening = true;
        if (!seeking)
        {
            IsPlaying = false;
            Duration = item.Track.Duration;
        }
        Elapsed = start;
        try
        {
            await _audioFileCommit;
            if (request != _transportRequest || _lifetime.IsCancellationRequested)
            {
                return;
            }
            if (!await _player.LoadAsync(item.Track.Path, start, play) || request != _transportRequest)
            {
                return;
            }
            Duration = _player.Duration;
            Elapsed = _player.Position;
            IsPlaying = _player.IsPlaying;
            IsOpening = false;
            Status = "";
            if (play && !seeking)
            {
                await _store.RecordPlayAsync(item.Track, _lifetime.Token, playlistId);
                if (playlistId.HasValue)
                {
                    await RefreshPlaylistsAsync();
                }
                await RefreshCurrentTrackAsync(item);
                await RefreshHomeAsync();
            }
        }
        catch (Exception) when (request != _transportRequest)
        {
            // A newer transport request owns the display.
        }
        catch
        {
            IsPlaying = _player.IsPlaying;
            throw;
        }
        finally
        {
            if (request == _transportRequest)
            {
                _seekPending = false;
                IsOpening = false;
            }
        }
    }

    private async Task StopAsync(bool retainElapsed = false)
    {
        var request = ++_transportRequest;
        _seekPending = false;
        await _player.EndAsync();
        if (request != _transportRequest)
        {
            return;
        }
        IsOpening = IsPlaying = false;
        Elapsed = retainElapsed ? Duration : 0;
        if (CurrentTrack is null)
        {
            Duration = 0;
        }
    }

    /// <summary>
    /// Returns the tracks that will play after the current one, in playback order.
    /// </summary>
    internal QueueItem[] GetUpNext(int count)
    {
        if (Shuffle)
        {
            return _shuffleRemaining.Take(count).ToArray();
        }

        var index = CurrentQueueItem is { } current ? Queue.IndexOf(current) : -1;
        var upcoming = Queue.Skip(index + 1);
        if (Repeat == RepeatMode.All)
        {
            upcoming = upcoming.Concat(Queue.Take(index));
        }
        return upcoming.Take(count).ToArray();
    }

    private void ResetShuffle()
    {
        _shuffleHistory.Clear();
        _shuffleRemaining.Clear();
        if (Shuffle)
        {
            FillShuffleBag();
        }
    }

    private void FillShuffleBag()
    {
        _shuffleRemaining.AddRange(Queue.Where(item => item != CurrentQueueItem));
        Random.Shared.Shuffle(CollectionsMarshal.AsSpan(_shuffleRemaining));
    }
}
