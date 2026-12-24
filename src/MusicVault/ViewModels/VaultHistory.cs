/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace MusicVault;

/// <summary>
/// A page the user can return to with the back button.
/// </summary>
internal sealed record VaultPage(VaultScreen Screen, CatalogView View = CatalogView.Songs, string Search = "",
    Playlist? Playlist = null, Album? Album = null)
{
    /// <summary>
    /// Compares what the pages show. Search text and refreshed playlist or album details don't make a different page.
    /// </summary>
    internal bool IsSamePage(VaultPage other) => Screen == other.Screen && View == other.View
        && Playlist?.Id == other.Playlist?.Id
        && (Album is null ? other.Album is null : other.Album is not null && IsAlbum(other.Album));

    internal bool IsAlbum(Album album) => Album is not null
        && string.Equals(Album.Title, album.Title, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Album.Artist, album.Artist, StringComparison.OrdinalIgnoreCase);
}

public partial class VaultViewModel
{
    private readonly List<VaultPage> _visitedPages = [];
    private bool _goingBack;

    /// <summary>
    /// Gets a value that indicates whether there is an earlier page to return to.
    /// </summary>
    internal bool CanGoBack => _visitedPages.Count > 0;

    /// <summary>
    /// Returns to the page shown before the current one. Does nothing when there is no earlier page.
    /// </summary>
    internal Task GoBackAsync()
    {
        if (_visitedPages.Count == 0)
        {
            return Task.CompletedTask;
        }

        var page = _visitedPages[^1];
        _visitedPages.RemoveAt(_visitedPages.Count - 1);
        // Every navigation method changes the page before it first awaits, so the flag only needs to cover the call.
        _goingBack = true;
        try
        {
            RestoreSearch(page.Search);
            switch (page.Screen)
            {
                case VaultScreen.Playlist:
                    return OpenPlaylistAsync(Playlists.FirstOrDefault(playlist => playlist.Id == page.Playlist!.Id));
                case VaultScreen.Album:
                    return OpenAlbumAsync(page.Album);
                case VaultScreen.Catalog:
                    ShowCatalog(page.View.ToString());
                    break;
                case VaultScreen.Home:
                    NavigateHome();
                    break;
                default:
                    SetDestination(page);
                    break;
            }
            return Task.CompletedTask;
        }
        finally
        {
            _goingBack = false;
        }
    }

    private VaultPage CurrentPage() => Screen == VaultScreen.Catalog
        ? new(Screen, _catalogView, _catalogView == CatalogView.Favorites ? "" : Search)
        : new(Screen, Playlist: ActivePlaylist, Album: ActiveAlbum);

    private void RememberPage()
    {
        // A playlist or album page without its item has nothing to return to.
        if (_goingBack || (IsCollection && ActivePlaylist is null && ActiveAlbum is null))
        {
            return;
        }
        _visitedPages.Add(CurrentPage());
    }

    /// <summary>
    /// Forgets deleted playlists, along with any repeated page their removal leaves behind.
    /// </summary>
    partial void OnPlaylistsChanged(IReadOnlyList<Playlist> value)
    {
        var ids = value.Select(playlist => playlist.Id).ToHashSet();
        if (_visitedPages.RemoveAll(page => page.Playlist is { } playlist && !ids.Contains(playlist.Id)) == 0)
        {
            return;
        }
        var next = CurrentPage();
        for (var i = _visitedPages.Count - 1; i >= 0; i--)
        {
            if (_visitedPages[i].IsSamePage(next))
            {
                _visitedPages.RemoveAt(i);
            }
            else
            {
                next = _visitedPages[i];
            }
        }
    }

    private void UpdateRememberedAlbum(Album album, Func<Album, Album> update)
    {
        for (var i = 0; i < _visitedPages.Count; i++)
        {
            if (_visitedPages[i] is { Album: { } remembered } page && page.IsAlbum(album))
            {
                _visitedPages[i] = page with { Album = update(remembered) };
            }
        }
    }
}
