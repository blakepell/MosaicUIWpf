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

namespace MusicVault;

/// <summary>Writes audio tags to a staged copy before replacing the original file.</summary>
internal static class AudioTagFile
{
    internal static Task<long> WriteTrackTagsAsync(string path, TrackTags values, Func<Action, Task> commit,
        CancellationToken token) => WriteAsync(path, audio =>
    {
        if (Mp3Artwork.Supports(path))
        {
            audio.GetTag(TagLib.TagTypes.Id3v2, true);
        }
        var tag = audio.Tag;
        tag.Title = values.Title;
        tag.Album = values.Album;
        tag.Track = (uint)values.Number;
        if ((tag.JoinedPerformers ?? "") != values.Artist)
        {
            tag.Performers = values.Artist.Length == 0 ? [] : [values.Artist];
        }
        if ((tag.JoinedAlbumArtists ?? "") != values.AlbumArtist)
        {
            tag.AlbumArtists = values.AlbumArtist.Length == 0 ? [] : [values.AlbumArtist];
        }
    }, commit, token, tag => (tag.Title ?? "") == values.Title && (tag.Album ?? "") == values.Album
        && tag.Track == (uint)values.Number && (tag.JoinedPerformers ?? "") == values.Artist
        && (tag.JoinedAlbumArtists ?? "") == values.AlbumArtist);

    internal static async Task<long> WriteAsync(string path, Action<TagLib.File> edit, Func<Action, Task> commit,
        CancellationToken token, Func<TagLib.Tag, bool>? verify = null)
    {
        var stagedPath = Path.Combine(Path.GetDirectoryName(path)!, $".music-vault-{Guid.NewGuid():N}.tmp");
        try
        {
            var original = await Task.Run(() => Stage(path, stagedPath, edit, verify, token), token);
            await commit(() =>
            {
                token.ThrowIfCancellationRequested();
                var current = new FileInfo(path);
                if (current.LastWriteTimeUtc != original.Stamp || current.Length != original.Length)
                {
                    throw new IOException("The audio file changed while its tags were being prepared. Try again.");
                }
                File.Replace(stagedPath, path, null);
            });
            return File.GetLastWriteTimeUtc(path).Ticks;
        }
        finally
        {
            try
            {
                File.Delete(stagedPath);
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("Could not delete staged audio file: {0}", ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("Could not delete staged audio file: {0}", ex.Message);
            }
        }
    }

    private static (DateTime Stamp, long Length) Stage(string path, string stagedPath, Action<TagLib.File> edit,
        Func<TagLib.Tag, bool>? verify, CancellationToken token)
    {
        DateTime stamp;
        long length;
        using (var source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var copy = File.Open(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stamp = File.GetLastWriteTimeUtc(path);
            length = source.Length;
            source.CopyTo(copy);
        }
        token.ThrowIfCancellationRequested();

        var mime = $"taglib/{Path.GetExtension(path).TrimStart('.').ToLowerInvariant()}";
        var readStyle = verify is null ? TagLib.ReadStyle.None : TagLib.ReadStyle.Average;
        using (var audio = TagLib.File.Create(stagedPath, mime, readStyle))
        {
            if (!audio.Writeable)
            {
                throw new IOException("The file’s tags are not writable.");
            }
            edit(audio);
            audio.Save();
        }
        if (verify is not null)
        {
            using var saved = TagLib.File.Create(stagedPath, mime, TagLib.ReadStyle.None);
            if (!verify(saved.Tag))
            {
                throw new NotSupportedException("The file’s tag format could not store the edited fields.");
            }
        }
        if (File.GetLastWriteTimeUtc(stagedPath) == stamp)
        {
            // The catalog uses the file timestamp to refresh cached images.
            File.SetLastWriteTimeUtc(stagedPath, stamp.AddSeconds(2));
        }
        return (stamp, length);
    }
}
