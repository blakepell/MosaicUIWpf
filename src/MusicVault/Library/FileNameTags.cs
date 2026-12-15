/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace MusicVault;

/// <summary>
/// Reads song details from file names such as "Artist - Album - 04 - Song.mp3".
/// </summary>
internal static partial class FileNameTags
{
    // Bare numbers above this are more likely to be a numeric album title than a track number.
    private const int HighestUnpaddedTrack = 18;

    /// <summary>
    /// Parses a file name. Details that the name does not contain are null.
    /// </summary>
    /// <remarks>
    /// Recognized forms, each with an optional leading track number:
    /// Song; Artist - Song; Artist - Album - Song; Artist - Track - Song; Artist - Album - Track - Song.
    /// </remarks>
    internal static TrackEdits Parse(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (!name.Contains(' '))
        {
            name = name.Replace('_', ' ');
        }
        var parts = Separator().Split(name).Select(part => part.Trim()).Where(part => part.Length > 0).ToList();
        string? artist = null;
        string? album = null;
        (int? Disc, int Track)? number = null;

        // One or two digits are a track number. A bare three digits can be an artist, such as 311.
        if (parts.Count > 1 && ReadNumber(parts[0]) is { } leading && !(parts[0].Length == 3 && parts[0].All(char.IsDigit)))
        {
            number = leading;
            parts.RemoveAt(0);
        }
        else if (parts.Count > 0)
        {
            parts[0] = TakeNumberPrefix(parts[0], ref number);
        }

        if (parts.Count > 1)
        {
            artist = parts[0];
            parts.RemoveAt(0);
        }
        // "Artist - 1999 - Album - Song" has a year that the catalog does not store.
        if (parts.Count > 2 && Year().IsMatch(parts[0]) && ReadNumber(parts[1]) is null)
        {
            parts.RemoveAt(0);
        }
        if (parts.Count > 2 && ReadNumber(parts[1]) is { } afterAlbum)
        {
            album = parts[0];
            number = afterAlbum;
            parts.RemoveRange(0, 2);
        }
        else if (parts.Count > 1 && ReadNumber(parts[0]) is { } afterArtist
            && (!parts[0].All(char.IsDigit) || parts[0][0] == '0' || afterArtist.Track <= HighestUnpaddedTrack))
        {
            number = afterArtist;
            parts.RemoveAt(0);
        }
        else if (parts.Count > 1)
        {
            album = parts[0];
            parts.RemoveAt(0);
        }

        if (parts.Count > 0)
        {
            parts[0] = TakeNumberPrefix(parts[0], ref number);
        }
        var title = string.Join(" - ", parts);
        return new(title.Length > 0 ? title : null, artist, album, null, number?.Disc, number?.Track);
    }

    private static (int? Disc, int Track)? ReadNumber(string text) => ToNumber(Number().Match(text));

    private static string TakeNumberPrefix(string text, ref (int? Disc, int Track)? number)
    {
        var match = NumberPrefix().Match(text);
        if (ToNumber(match) is not { } prefix)
        {
            return text;
        }
        number ??= prefix;
        return text[match.Length..];
    }

    private static (int? Disc, int Track)? ToNumber(Match match)
    {
        if (!match.Success)
        {
            return null;
        }
        var track = int.Parse(match.Groups["track"].ValueSpan, CultureInfo.InvariantCulture);
        if (track == 0)
        {
            return null;
        }
        var disc = match.Groups["disc"];
        return (disc.Success ? int.Parse(disc.ValueSpan, CultureInfo.InvariantCulture) : null, track);
    }

    // A hyphen needs a space on at least one side, which keeps names such as Jay-Z together.
    [GeneratedRegex(@"\s+[-–—]+\s*|\s*[-–—]+\s+")]
    private static partial Regex Separator();

    [GeneratedRegex(@"^(?:(?:track\s*|#)?(?<track>[0-9]{1,3})|(?<disc>[1-9])[-.](?<track>[0-9]{2}))$", RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    // Requires punctuation or a leading zero so titles such as 99 Problems stay intact.
    [GeneratedRegex(@"^(?:(?<track>[0-9]{1,2})[.)]\s+|(?<track>0[0-9])\s+|(?<disc>[1-9])[-.](?<track>[0-9]{2})\s+)(?=\S)")]
    private static partial Regex NumberPrefix();

    [GeneratedRegex(@"^[(\[]?(?:19|20)[0-9]{2}[)\]]?$")]
    private static partial Regex Year();
}
