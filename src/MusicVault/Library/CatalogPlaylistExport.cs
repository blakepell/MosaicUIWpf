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
using System.Text;
using System.Text.RegularExpressions;

namespace MusicVault;

internal sealed partial class CatalogStore
{
    internal Task ExportPlaylistAsync(Playlist playlist, string folder, CancellationToken token) => ReadAsync(db =>
    {
        var tracks = ReadTracks(db, new(CatalogView.Playlist, "", playlist), 0, -1, token);
        WritePlaylistFile(folder, tracks, token, stagedPath => MoveToNewPlaylistFile(stagedPath, folder, playlist.Name, token));
        return 0;
    }, token);

    internal async Task SavePlaylistToM3uAsync(Playlist playlist, string? folder, CancellationToken token)
    {
        string? createdPath = null;
        try
        {
            await WriteAsync((db, tx) =>
            {
                using var current = Sql(db, "SELECT path FROM playlists WHERE id=$id", tx, ("$id", playlist.Id));
                var value = current.ExecuteScalar() ?? throw new IOException("The playlist no longer exists.");
                var path = value as string;
                var tracks = ReadTracks(db, new(CatalogView.Playlist, "", playlist), 0, -1, token, tx);
                if (!string.IsNullOrWhiteSpace(path))
                {
                    WritePlaylistFile(Path.GetDirectoryName(path)!, tracks, token,
                        stagedPath => File.Move(stagedPath, path, overwrite: true));
                    return 0;
                }

                if (string.IsNullOrWhiteSpace(folder))
                {
                    throw new IOException("Choose a playlist folder in Settings before saving new M3U files.");
                }

                db.CreateCollation("vault_path", StringComparer.OrdinalIgnoreCase.Compare);
                using var associated = Sql(db, "SELECT 1 FROM playlists WHERE path=$path COLLATE vault_path LIMIT 1", tx,
                    ("$path", ""));
                WritePlaylistFile(folder, tracks, token, stagedPath =>
                {
                    var newPath = MoveToNewPlaylistFile(stagedPath, folder, playlist.Name, token, candidate =>
                    {
                        associated.Parameters["$path"].Value = candidate;
                        return associated.ExecuteScalar() is not null;
                    });
                    createdPath = newPath;
                    using var link = Sql(db, "UPDATE playlists SET filename=$name,path=$path WHERE id=$id", tx,
                        ("$name", Path.GetFileName(newPath)), ("$path", newPath), ("$id", playlist.Id));
                    link.ExecuteNonQuery();
                });
                return 0;
            }, token).ConfigureAwait(false);
        }
        catch
        {
            if (createdPath is not null)
            {
                DeletePlaylistFileIfPossible(createdPath);
            }
            throw;
        }
    }

    private static void WritePlaylistFile(string folder, IReadOnlyList<Track> tracks, CancellationToken token, Action<string> publish)
    {
        var temporaryPath = Path.Combine(folder, Path.GetRandomFileName() + ".tmp");
        var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write);
        try
        {
            using (file)
            using (var writer = new StreamWriter(file, new UTF8Encoding(true)))
            {
                writer.WriteLine("#EXTM3U");
                foreach (var track in tracks)
                {
                    token.ThrowIfCancellationRequested();
                    writer.WriteLine(track.Path);
                }
            }
            token.ThrowIfCancellationRequested();
            publish(temporaryPath);
        }
        finally
        {
            DeletePlaylistFileIfPossible(temporaryPath);
        }
    }

    private static string MoveToNewPlaylistFile(string stagedPath, string folder, string playlistName, CancellationToken token,
        Func<string, bool>? isAssociated = null)
    {
        var name = PlaylistFileName(playlistName);
        for (var suffix = 1; ; suffix++)
        {
            token.ThrowIfCancellationRequested();
            var fileName = suffix == 1 ? $"{name}.m3u" : $"{name} ({suffix}).m3u";
            var destination = Path.Combine(folder, fileName);
            if (Path.Exists(destination) || isAssociated?.Invoke(destination) == true)
            {
                continue;
            }
            try
            {
                File.Move(stagedPath, destination);
                return destination;
            }
            catch (IOException) when (Path.Exists(destination))
            {
                // Another process took this name after the existence check.
            }
        }
    }

    private static void DeletePlaylistFileIfPossible(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not clean up playlist file {0}: {1}", path, ex.Message);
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
