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
using System.Text;
using System.Text.RegularExpressions;

namespace MusicVault;

internal sealed partial class CatalogStore
{
    internal async Task ExportPlaylistAsync(Playlist playlist, string folder, CancellationToken token)
    {
        var tracks = await TracksAsync(new(CatalogView.Playlist, "", playlist), token).ConfigureAwait(false);
        var name = PlaylistFileName(playlist.Name);
        var temporaryPath = Path.Combine(folder, Path.GetRandomFileName() + ".tmp");
        var lines = tracks.Select(track => track.Path).Prepend("#EXTM3U");
        try
        {
            await File.WriteAllLinesAsync(temporaryPath, lines, new UTF8Encoding(true), token).ConfigureAwait(false);
            for (var suffix = 1; ; suffix++)
            {
                token.ThrowIfCancellationRequested();
                var fileName = suffix == 1 ? $"{name}.m3u" : $"{name} ({suffix}).m3u";
                var destination = Path.Combine(folder, fileName);
                if (Path.Exists(destination))
                {
                    continue;
                }
                try
                {
                    File.Move(temporaryPath, destination);
                    return;
                }
                catch (IOException) when (Path.Exists(destination))
                {
                    // Another process took this name after the existence check.
                }
            }
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static string PlaylistFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        name = string.Concat(name.Select(character => invalid.Contains(character) ? '_' : character)).Trim().TrimEnd('.');
        if (name.Length > 120)
        {
            name = name[..(char.IsHighSurrogate(name[119]) ? 119 : 120)];
        }
        if (name.Length == 0)
        {
            return "Playlist";
        }
        return Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]|CONIN\$|CONOUT\$)( *\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "_" + name : name;
    }
}
