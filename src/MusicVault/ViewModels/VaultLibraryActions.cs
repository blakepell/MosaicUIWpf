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
using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace MusicVault;

public partial class VaultViewModel
{
    /// <summary>
    /// Creates a dated archive of the saved settings and a snapshot of the catalog.
    /// </summary>
    /// <param name="settingsFolder">The folder that contains AppSettings.json.</param>
    /// <returns>The file name of the completed archive.</returns>
    internal Task<string> CreateBackupAsync(string settingsFolder)
    {
        var archiveName = FormattableString.Invariant($"{DateTime.Today:yyyy-MM-dd}_Backup.zip");
        var token = _lifetime.Token;
        return Task.Run(() =>
        {
            const string settingsName = "AppSettings.json";
            var backupFolder = Path.Combine(settingsFolder, "Backup");
            var workingFolder = Directory.CreateDirectory(Path.Combine(backupFolder, $".{Guid.NewGuid():N}"));
            try
            {
                const string catalogName = "catalog.db";
                var catalogSnapshot = Path.Combine(workingFolder.FullName, catalogName);
                _store.WriteSnapshot(catalogSnapshot);
                token.ThrowIfCancellationRequested();

                var temporaryArchive = Path.Combine(workingFolder.FullName, archiveName);
                using (var archive = ZipFile.Open(temporaryArchive, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(Path.Combine(settingsFolder, settingsName), settingsName);
                    archive.CreateEntryFromFile(catalogSnapshot, catalogName);
                }

                token.ThrowIfCancellationRequested();
                File.Move(temporaryArchive, Path.Combine(backupFolder, archiveName), overwrite: true);
                return archiveName;
            }
            finally
            {
                workingFolder.Delete(recursive: true);
            }
        }, token);
    }

    internal async Task<Playlist?> CreatePlaylistAsync(string name, string description)
    {
        Playlist? playlist = null;
        await RunUiAsync(async () =>
        {
            playlist = await _store.CreatePlaylistAsync(name, description, _lifetime.Token);
            await RefreshPlaylistsAsync();
            await OpenPlaylistAsync(playlist);
        });
        return playlist;
    }

    internal Task EditPlaylistAsync(Playlist playlist, string name, string description) => RunUiAsync(async () =>
    {
        await _store.EditPlaylistAsync(playlist, name, description, _lifetime.Token);
        await RefreshPlaylistsAsync();
    });

    internal Task SavePlaylistCoverAsync(Playlist playlist, string path) => RunUiAsync(async () =>
    {
        await _store.SavePlaylistCoverAsync(playlist, path, _lifetime.Token);
        await RefreshPlaylistsAsync();
    });

    internal Task DeletePlaylistAsync(Playlist playlist) => RunUiAsync(async () =>
    {
        await _store.DeletePlaylistAsync(playlist, _lifetime.Token);
        if (ActivePlaylist?.Id == playlist.Id)
        {
            NavigateHome();
        }
        await RefreshPlaylistsAsync();
    });

    internal Task ImportPlaylistsAsync(IReadOnlyList<string> paths) => RunUiAsync(async () =>
    {
        long? lastPlaylistId = null;
        var imported = 0;
        var skipped = 0;
        var succeeded = 0;
        string? firstFailure = null;
        foreach (var path in paths)
        {
            try
            {
                var result = await _store.ImportAsync(path, _lifetime.Token);
                lastPlaylistId = result.PlaylistId;
                imported += result.Imported;
                skipped += result.Skipped;
                succeeded++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                firstFailure ??= Path.GetFileName(path);
                Trace.TraceWarning("Could not import playlist {0}: {1}", path, ex.Message);
            }
        }

        if (lastPlaylistId is long id)
        {
            await RefreshPlaylistsAsync();
            await OpenPlaylistAsync(Playlists.FirstOrDefault(playlist => playlist.Id == id));
            await RefreshHomeAsync();
            RequestIndex(scan: false);
        }

        var summary = $"Processed {succeeded:N0} of {paths.Count:N0} playlist files. Added {imported:N0} tracks.";
        if (skipped > 0)
        {
            summary += $" Skipped {skipped:N0} missing or unsupported entries.";
        }
        if (firstFailure is not null)
        {
            summary += $" Could not read {firstFailure}.";
        }
        Status = summary;
    });

    internal Task ExportAllPlaylistsAsync(string folder) => RunUiAsync(async () =>
    {
        var playlists = await _store.PlaylistsAsync(_lifetime.Token);
        if (playlists.Count == 0)
        {
            Status = "There are no playlists to export.";
            return;
        }

        var exported = 0;
        try
        {
            foreach (var playlist in playlists)
            {
                await _store.ExportPlaylistAsync(playlist, folder, _lifetime.Token);
                exported++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not finish exporting playlists to {0}: {1}", folder, ex.Message);
            Status = $"Exported {exported:N0} of {playlists.Count:N0} playlists. {ex.Message}";
            return;
        }
        Status = $"Exported {exported:N0} playlists to {folder}.";
    });

    internal Task SavePlaylistsToM3uAsync(Func<string?> chooseFolder) => RunUiAsync(async () =>
    {
        var token = _lifetime.Token;
        var playlists = await _store.PlaylistsAsync(token);
        if (playlists.Count == 0)
        {
            Status = "There are no playlists to save.";
            return;
        }

        var folder = _settings.PlaylistExportFolder;
        if (playlists.Any(playlist => string.IsNullOrWhiteSpace(playlist.FilePath)) && !Directory.Exists(folder))
        {
            folder = chooseFolder();
            if (folder is null)
            {
                return;
            }
        }

        var saved = 0;
        string? firstFailure = null;
        foreach (var playlist in playlists)
        {
            try
            {
                await _store.SavePlaylistToM3uAsync(playlist, folder, token);
                saved++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or ArgumentException or NotSupportedException)
            {
                firstFailure ??= $"Could not save {playlist.Name}. {ex.Message}";
                Trace.TraceWarning("Could not save playlist {0} to M3U: {1}", playlist.Name, ex.Message);
            }
        }

        if (saved > 0)
        {
            await RefreshPlaylistsAsync();
        }
        Status = firstFailure is null
            ? $"Saved {saved:N0} playlists to M3U."
            : $"Saved {saved:N0} of {playlists.Count:N0} playlists to M3U. {firstFailure}";
    });

    internal Task AddToPlaylistAsync(Playlist playlist, LibraryEntry entry) => AddEntriesToPlaylistAsync(playlist, [entry]);

    internal Task AddEntriesToPlaylistAsync(Playlist playlist, IReadOnlyList<LibraryEntry> entries) => RunUiAsync(async () =>
    {
        var tracks = await ResolveEntriesAsync(entries);
        if (tracks.Count == 0)
        {
            Status = "No tracks are available for this entry.";
            return;
        }
        var added = await _store.AddToPlaylistAsync(playlist, tracks, _lifetime.Token);
        if (added == 0)
        {
            Status = $"The selected tracks are already in {playlist.Name}.";
            return;
        }
        await RefreshPlaylistsAsync();
        if (ActivePlaylist?.Id == playlist.Id)
        {
            await RefreshResultsAsync();
        }
        Status = $"Added {added:N0} {(added == 1 ? "track" : "tracks")} to {playlist.Name}.";
    });

    internal Task RemovePlaylistEntryAsync(Track track) => RunUiAsync(async () =>
    {
        if (ActivePlaylist is { } playlist && track.PlaylistEntryId > 0)
        {
            await _store.RemovePlaylistEntryAsync(playlist, track, _lifetime.Token);
            await RefreshPlaylistsAsync();
            await RefreshResultsAsync();
        }
    });

    internal Task MovePlaylistEntryAsync(Track track, Track target, bool after) => RunUiAsync(async () =>
    {
        if (ActivePlaylist is { } playlist && track.PlaylistEntryId > 0 && target.PlaylistEntryId > 0)
        {
            await _store.MoveEntryAsync(playlist, track, target, after, _lifetime.Token);
            await RefreshPlaylistsAsync();
            await RefreshResultsAsync();
        }
    });

    private readonly SemaphoreSlim _favoriteUpdates = new(1);

    internal Task ToggleFavoriteAsync(Track track) => SaveFavoritesAsync(async () =>
    {
        await _store.ToggleFavoriteAsync(track.Id, _lifetime.Token);
        await RefreshTrackAsync(track);
    });

    internal Task SetPlaylistFavoritesAsync(Playlist playlist, bool favorite) => SaveFavoritesAsync(async () =>
    {
        var ids = await _store.SetPlaylistFavoritesAsync(playlist, favorite, _lifetime.Token);
        QueueItem UpdateFavorite(QueueItem item) => ids.Contains(item.Track.Id) && item.Track.IsFavorite != favorite
            ? item with { Track = item.Track with { IsFavorite = favorite } }
            : item;

        var updatedQueue = Queue.Select(UpdateFavorite).ToArray();
        if (!Queue.SequenceEqual(updatedQueue))
        {
            Queue = new(updatedQueue);
            if (CurrentQueueItem is { } current)
            {
                CurrentQueueItem = UpdateFavorite(current);
            }
        }
        for (var i = 0; i < _shuffleRemaining.Count; i++)
        {
            _shuffleRemaining[i] = UpdateFavorite(_shuffleRemaining[i]);
        }
    });

    private Task SaveFavoritesAsync(Func<Task> save) => RunUiAsync(async () =>
    {
        await _favoriteUpdates.WaitAsync(_lifetime.Token);
        try
        {
            await save();
            await RefreshHomeAsync();
            await RefreshResultsAsync();
        }
        finally
        {
            _favoriteUpdates.Release();
        }
    });

    internal Task TogglePinAsync(LibraryEntry entry) => RunUiAsync(async () =>
    {
        var pinned = await _store.TogglePinAsync(entry, _lifetime.Token);
        if (entry is Album changed)
        {
            UpdateRememberedAlbum(changed, album => album with { IsPinned = pinned });
        }
        if (entry is Album && ActiveAlbum is { } album
            && string.Equals(entry.Title, album.Title, StringComparison.OrdinalIgnoreCase)
            && string.Equals(entry.Artist, album.Artist, StringComparison.OrdinalIgnoreCase))
        {
            ActiveAlbum = album with { IsPinned = pinned };
        }
        else if (entry is Track track)
        {
            await RefreshTrackAsync(track);
        }
        await RefreshHomeAsync();
        await RefreshResultsAsync();
    });

    internal Task EditTrackAsync(Track track, TrackTags tags) => RunUiAsync(async () =>
    {
        var token = _lifetime.Token;
        Status = "Saving song details…";
        await _store.EditTrackAsync(track, tags, token);
        string? fileError = null;
        long? stamp = null;
        try
        {
            stamp = await AudioTagFile.WriteTrackTagsAsync(track.Path, tags,
                commit => CommitAudioFileAsync(track, commit, token), token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or FormatException or TagLib.UnsupportedFormatException or TagLib.CorruptFileException)
        {
            fileError = ex.Message;
            Trace.TraceWarning("Could not save song tags to {0}: {1}", track.Path, ex.Message);
        }
        if (stamp is long updatedStamp)
        {
            await _store.UpdateFileStampAsync(track, updatedStamp, token);
        }
        await RefreshTrackAsync(track);
        await RefreshHomeAsync();
        await RefreshResultsAsync();
        Status = fileError is null
            ? "Song details saved in Music Vault and in the audio file."
            : $"Song details saved in Music Vault. Could not update the audio file. {fileError}";
    });

    internal Task EditAlbumAsync(Album album, string title, string artist) => RunUiAsync(async () =>
    {
        await _store.EditAlbumAsync(album, title, artist, _lifetime.Token);
        UpdateRememberedAlbum(album, remembered => remembered with { Title = title, Artist = artist });
        if (ActiveAlbum is { } active && active.Title == album.Title && active.Artist == album.Artist)
        {
            ActiveAlbum = album with { Title = title, Artist = artist };
        }
        if (CurrentTrack is { } current && current.Album == album.Title && current.AlbumArtist == album.Artist)
        {
            await RefreshTrackAsync(current);
        }
        await RefreshHomeAsync();
        await RefreshResultsAsync();
    });

    private async Task<Track?> RefreshTrackAsync(Track track)
    {
        if (await _store.FindTrackAsync(track.Id, _lifetime.Token) is not { } updated)
        {
            return null;
        }
        for (var i = 0; i < Queue.Count; i++)
        {
            var item = Queue[i];
            if (item.Track.Id != updated.Id)
            {
                continue;
            }
            var replacement = WithMetadata(item, updated);
            Queue[i] = replacement;
            if (CurrentQueueItem?.Key == item.Key)
            {
                CurrentQueueItem = replacement;
            }
            var shuffleIndex = _shuffleRemaining.IndexOf(item);
            if (shuffleIndex >= 0)
            {
                _shuffleRemaining[shuffleIndex] = replacement;
            }
        }
        return updated;
    }

    private Task RefreshCurrentTrackAsync() => CurrentQueueItem is { } item ? RefreshCurrentTrackAsync(item) : Task.CompletedTask;

    private async Task RefreshCurrentTrackAsync(QueueItem item)
    {
        var updated = await _store.FindTrackAsync(item.Track.Id, _lifetime.Token);
        if (updated is null || CurrentQueueItem is not { } current || current.Key != item.Key)
        {
            return;
        }
        var replacement = WithMetadata(current, updated);
        var index = Queue.IndexOf(current);
        if (replacement != current && index >= 0)
        {
            Queue[index] = replacement;
            CurrentQueueItem = replacement;
        }
    }

    private static QueueItem WithMetadata(QueueItem item, Track track) =>
        item with { Track = track with { PlaylistEntryId = item.Track.PlaylistEntryId, Position = item.Track.Position } };

    private async Task<IReadOnlyList<Track>> ResolveEntryAsync(LibraryEntry entry) => entry is Track track ? [track] :
        await _store.TracksAsync(new(CatalogView.Album, "", null, (Album)entry), _lifetime.Token);

    private async Task<IReadOnlyList<Track>> ResolveEntriesAsync(IReadOnlyList<LibraryEntry> entries)
    {
        if (entries.Count == 1)
        {
            return await ResolveEntryAsync(entries[0]);
        }

        var tracks = new List<Track>();
        foreach (var entry in entries)
        {
            tracks.AddRange(await ResolveEntryAsync(entry));
        }
        return tracks;
    }
}
