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
using System.Windows;
using System.Windows.Media.Imaging;

namespace MusicVault;

public partial class VaultViewModel
{
    private Task _audioFileCommit = Task.CompletedTask;

    internal Task CopyArtworkAsync(Track? track, string? playlistCoverPath = null) => RunUiAsync(async () =>
    {
        const int copySize = 1600;
        var token = _lifetime.Token;
        var image = await Task.Run(() =>
        {
            var cover = playlistCoverPath is null ? null : ArtworkCache.ReadPlaylistImage(playlistCoverPath, copySize);
            return cover ?? (track is null ? null : ArtworkCache.ReadTrackImage(track, copySize));
        }, token);
        if (image is null)
        {
            Status = "There is no album artwork to copy.";
            return;
        }

        token.ThrowIfCancellationRequested();
        Clipboard.SetImage(image);
        Status = "Album artwork copied.";
    });

    internal Task PasteArtworkAsync(Track track) => RunUiAsync(async () =>
    {
        if (ReadClipboardArtwork() is { } image)
        {
            await SaveArtworkImageAsync(track, image, _lifetime.Token);
        }
    });

    internal Task PastePlaylistCoverAsync(Playlist playlist) => RunUiAsync(async () =>
    {
        if (ReadClipboardArtwork() is not { } image)
        {
            return;
        }

        await _store.SavePlaylistCoverAsync(playlist, image, _lifetime.Token);
        await RefreshPlaylistsAsync();
        Status = "Playlist cover art saved.";
    });

    private BitmapSource? ReadClipboardArtwork()
    {
        if (Clipboard.GetImage() is not { } image)
        {
            Status = "Copy an image before pasting album artwork.";
            return null;
        }

        image.Freeze();
        return image;
    }

    internal Task SaveArtworkFileAsync(Track track, string path) => RunUiAsync(async () =>
    {
        var token = _lifetime.Token;
        var image = await Task.Run(() =>
        {
            using var stream = File.OpenRead(path);
            return ArtworkCache.Decode(stream, 1600);
        }, token);
        await SaveArtworkImageAsync(track, image, token);
    });

    private async Task SaveArtworkImageAsync(Track track, BitmapSource image, CancellationToken token)
    {
        var embed = Mp3Artwork.Supports(track.Path);
        Status = "Saving album artwork…";
        var data = await Task.Run(() => ArtworkCache.Encode(image, embed
            ? new JpegBitmapEncoder { QualityLevel = 92 }
            : new PngBitmapEncoder()), token);
        if (embed)
        {
            await SaveEmbeddedArtworkAsync(track, data, token);
        }
        else
        {
            await _store.SaveTrackArtworkAsync(track, data, token);
            await RefreshArtworkAsync(track);
            Status = "Album artwork saved in Music Vault.";
        }
    }

    internal Task SaveArtworkAsync(Track track, AlbumArtMatch match) => RunUiAsync(async () =>
    {
        var token = _lifetime.Token;
        Status = "Downloading album artwork…";
        var image = await AlbumArtService.DownloadAsync(match, token);
        await SaveEmbeddedArtworkAsync(track, image, token);
    });

    private async Task SaveEmbeddedArtworkAsync(Track track, byte[] image, CancellationToken token)
    {
        Status = "Saving album artwork to the MP3…";
        var stamp = await Mp3Artwork.WriteAsync(track.Path, image, commit => CommitAudioFileAsync(track, commit, token), token);
        // The artwork is already on disk, so finish recording it even if the request is canceled.
        await _store.UpdateFileStampAsync(track, stamp, CancellationToken.None, artworkSaved: true);
        await RefreshArtworkAsync(track);
        Status = "Album artwork saved to the MP3.";
    }

    private async Task RefreshArtworkAsync(Track track)
    {
        var updated = await RefreshTrackAsync(track);
        if (updated is not null && PlaylistCover?.Id == updated.Id)
        {
            PlaylistCover = updated;
        }
        if (updated is not null && ActiveAlbum is { } album && album.Cover.Id == updated.Id)
        {
            ActiveAlbum = album with { CoverTrack = updated };
        }
        await RefreshHomeAsync();
        await RefreshResultsAsync();
    }

    private async Task CommitAudioFileAsync(Track track, Action commit, CancellationToken token)
    {
        while (!_audioFileCommit.IsCompleted)
        {
            await _audioFileCommit;
        }
        token.ThrowIfCancellationRequested();
        var current = CurrentQueueItem;
        var editingCurrent = current?.Track.Id == track.Id;
        if (editingCurrent && IsOpening)
        {
            throw new IOException("Playback is opening this file. Try saving again in a moment.");
        }

        var resume = editingCurrent && _player.HasSource;
        var playing = IsPlaying;
        var position = resume ? _player.Position : 0;
        var transport = _transportRequest;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _audioFileCommit = finished.Task;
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
