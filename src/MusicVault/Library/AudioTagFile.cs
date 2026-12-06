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

/// <summary>
/// Writes audio tags to a staged copy before replacing the original file.
/// </summary>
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

    internal static Task<long> WriteScriptTagsAsync(string path, TrackEdits edits, Func<Action, Task> commit,
        Action<Action, long, TrackTagChange> persist, CancellationToken token)
    {
        TrackFileTags? before = null;
        TrackTags? originalMetadata = null;
        TrackFileTags? expected = null;
        TrackFileTags? after = null;
        return WriteAsync(path, audio =>
        {
            before = TrackFileTags.Read(audio.Tag);
            originalMetadata = AudioFiles.ReadTags(audio, AudioFiles.FromFileName(path));
            if (Mp3Artwork.Supports(path))
            {
                audio.GetTag(TagLib.TagTypes.Id3v2, true);
            }
            var tag = audio.Tag;
            expected = new(
                edits.Title ?? before.Title, edits.Artist is null ? before.Artists : ToNames(edits.Artist),
                edits.Album ?? before.Album, edits.AlbumArtist is null ? before.AlbumArtists : ToNames(edits.AlbumArtist),
                edits.Disc is int disc ? (uint)disc : before.Disc,
                edits.TrackNumber is int number ? (uint)number : before.TrackNumber);
            if (edits.Title is not null)
            {
                tag.Title = expected.Title;
            }
            if (edits.Artist is not null)
            {
                tag.Performers = expected.Artists;
            }
            if (edits.Album is not null)
            {
                tag.Album = expected.Album;
            }
            if (edits.AlbumArtist is not null)
            {
                tag.AlbumArtists = expected.AlbumArtists;
            }
            if (edits.Disc.HasValue)
            {
                tag.Disc = expected.Disc;
            }
            if (edits.TrackNumber.HasValue)
            {
                tag.Track = expected.TrackNumber;
            }
        }, commit, token, tag =>
        {
            after = TrackFileTags.Read(tag);
            // Verify the desired values, including performer arrays and unedited fields.
            return expected!.Matches(after);
        }, (replace, stamp) => persist(replace, stamp, new(before!, after!, originalMetadata!)));
    }

    private static string[] ToNames(string value) => value.Length == 0 ? [] : [value];

    internal static async Task<long> WriteAsync(string path, Action<TagLib.File> edit, Func<Action, Task> commit,
        CancellationToken token, Func<TagLib.Tag, bool>? verify = null, Action<Action, long>? persist = null)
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
                if (persist is null)
                {
                    File.Replace(stagedPath, path, null);
                }
                else
                {
                    ReplaceWithCatalogUpdate(stagedPath, path, persist);
                }
            });
            return File.GetLastWriteTimeUtc(path).Ticks;
        }
        finally
        {
            DeleteTemporaryFile(stagedPath);
        }
    }

    private static void ReplaceWithCatalogUpdate(string stagedPath, string path, Action<Action, long> persist)
    {
        var backup = stagedPath + ".bak";
        var replaced = false;
        try
        {
            persist(() =>
            {
                File.Replace(stagedPath, path, backup);
                replaced = true;
            }, File.GetLastWriteTimeUtc(stagedPath).Ticks);
        }
        catch (Exception saveError) when (replaced)
        {
            try
            {
                File.Replace(backup, path, null);
            }
            catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Could not restore the original audio file. Its backup is at “{backup}”.",
                    new AggregateException(saveError, restoreError));
            }
            throw;
        }
        DeleteTemporaryFile(backup);
    }

    private static void DeleteTemporaryFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not delete temporary audio file: {0}", ex.Message);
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

/// <summary>
/// Captures the original catalog metadata and the edited file tags.
/// </summary>
internal sealed record TrackTagChange(TrackFileTags Before, TrackFileTags After, TrackTags OriginalMetadata);

/// <summary>
/// Captures the editable fields as stored in the audio file.
/// </summary>
internal sealed record TrackFileTags(string? Title, string[] Artists, string? Album, string[] AlbumArtists,
    uint Disc, uint TrackNumber)
{
    internal static TrackFileTags Read(TagLib.Tag tag) =>
        new(tag.Title, tag.Performers, tag.Album, tag.AlbumArtists, tag.Disc, tag.Track);

    internal bool Matches(TrackFileTags other) =>
        (Title ?? "") == (other.Title ?? "") && (Album ?? "") == (other.Album ?? "") &&
        Disc == other.Disc && TrackNumber == other.TrackNumber &&
        Artists.SequenceEqual(other.Artists) && AlbumArtists.SequenceEqual(other.AlbumArtists);
}
