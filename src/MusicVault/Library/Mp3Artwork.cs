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

/// <summary>
/// Updates the front cover in an MP3’s ID3v2 tags.
/// </summary>
internal static class Mp3Artwork
{
    internal static bool Supports(string path) =>
        string.Equals(Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase);

    internal static Task<long> WriteAsync(string path, byte[] image, Func<Action, Task> commit, CancellationToken token)
    {
        if (!Supports(path))
        {
            throw new NotSupportedException("Album artwork can be embedded in MP3 files.");
        }

        return AudioTagFile.WriteAsync(path, audio =>
        {
            var tag = audio.GetTag(TagLib.TagTypes.Id3v2, true);
            var front = new TagLib.Picture(new TagLib.ByteVector(image))
            {
                Type = TagLib.PictureType.FrontCover,
                MimeType = "image/jpeg",
                Description = "Front cover"
            };
            tag.Pictures = [front, .. tag.Pictures.Where(picture => picture.Type != TagLib.PictureType.FrontCover)];
        }, commit, token);
    }
}
