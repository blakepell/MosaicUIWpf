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

/// <summary>Updates an MP3's front cover using a staged copy of the file.</summary>
internal static class Mp3Artwork
{
    internal static bool Supports(string path) =>
        string.Equals(Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase);

    internal static async Task<long> WriteAsync(string path, byte[] image, Func<Action, Task> commit,
        CancellationToken token)
    {
        var stagedPath = Path.Combine(Path.GetDirectoryName(path)!, $".music-vault-{Guid.NewGuid():N}.tmp");
        try
        {
            var original = await Task.Run(() => Stage(path, stagedPath, image, token), token);
            await commit(() =>
            {
                token.ThrowIfCancellationRequested();
                var current = new FileInfo(path);
                if (current.LastWriteTimeUtc != original.Stamp || current.Length != original.Length)
                {
                    throw new IOException("The MP3 changed while its artwork was being prepared. Try again.");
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
                Trace.TraceWarning("Could not delete staged MP3 artwork file: {0}", ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("Could not delete staged MP3 artwork file: {0}", ex.Message);
            }
        }
    }

    private static (DateTime Stamp, long Length) Stage(string path, string stagedPath, byte[] image,
        CancellationToken token)
    {
        if (!Supports(path))
        {
            throw new NotSupportedException("Album artwork can be embedded in MP3 files.");
        }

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

        using var audio = TagLib.File.Create(stagedPath, "taglib/mp3", TagLib.ReadStyle.None);
        var tag = audio.GetTag(TagLib.TagTypes.Id3v2, true);
        var front = new TagLib.Picture(new TagLib.ByteVector(image))
        {
            Type = TagLib.PictureType.FrontCover,
            MimeType = "image/jpeg",
            Description = "Front cover"
        };
        tag.Pictures = [front, .. tag.Pictures.Where(picture => picture.Type != TagLib.PictureType.FrontCover)];
        audio.Save();
        if (File.GetLastWriteTimeUtc(stagedPath) == stamp)
        {
            // The catalog uses the file timestamp to refresh cached images.
            File.SetLastWriteTimeUtc(stagedPath, stamp.AddSeconds(2));
        }
        return (stamp, length);
    }
}
