/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.IO;

namespace MusicVault;

public partial class VaultViewModel
{
    private Task _artworkCommit = Task.CompletedTask;

    internal Task SaveArtworkAsync(Track track, AlbumArtMatch match) => RunUiAsync(async () =>
    {
        var token = _lifetime.Token;
        Status = "Downloading album artwork…";
        var image = await AlbumArtService.DownloadAsync(match, token);
        Status = "Saving album artwork to the MP3…";
        var stamp = await Mp3Artwork.WriteAsync(track.Path, image, commit => CommitArtworkAsync(track, commit, token), token);
        await _store.UpdateArtworkStampAsync(track, stamp, token);
        await RefreshTrackAsync(track);
        if (PlaylistCover?.Id == track.Id)
        {
            PlaylistCover = PlaylistCover with { Stamp = stamp };
        }
        if (ActiveAlbum is { } album && album.Cover.Id == track.Id)
        {
            ActiveAlbum = album with { CoverTrack = album.Cover with { Stamp = stamp } };
        }
        await RefreshHomeAsync();
        await RefreshResultsAsync();
        Status = "Album artwork saved to the MP3.";
    });

    private async Task CommitArtworkAsync(Track track, Action commit, CancellationToken token)
    {
        var current = CurrentQueueItem;
        var editingCurrent = current?.Track.Id == track.Id;
        if (editingCurrent && IsOpening)
        {
            throw new IOException("Playback is opening this MP3. Try saving the artwork again in a moment.");
        }

        var resume = editingCurrent && _player.HasSource;
        var playing = IsPlaying;
        var position = resume ? _player.Position : 0;
        var transport = _transportRequest;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _artworkCommit = finished.Task;
        try
        {
            if (resume)
            {
                IsOpening = true;
                await _player.EndAsync();
            }
            await Task.Run(commit, token);
        }
        finally
        {
            finished.SetResult();
            if (resume && transport == _transportRequest && !token.IsCancellationRequested)
            {
                // Reopen the edited file at the same position without recording another play.
                await StartAsync(current!, start: position, play: playing, seeking: true);
            }
        }
    }
}
