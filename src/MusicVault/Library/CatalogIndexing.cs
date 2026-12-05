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
using Microsoft.Data.Sqlite;

namespace MusicVault;

internal sealed partial class CatalogStore
{
    private const int ScanBatchSize = 500;
    private const int MetadataBatchSize = 64;

    internal Task UpdateFileStampAsync(Track track, long stamp, CancellationToken token, bool artworkSaved = false) =>
        ChangeAsync("""
            UPDATE tracks SET stamp=$stamp,has_album_art=MAX(has_album_art,$artworkSaved)
            WHERE id=$id AND path=$path
            """, token, ("$stamp", stamp), ("$artworkSaved", artworkSaved), ("$id", track.Id), ("$path", track.Path));

    internal Task<FolderScan> ScanFolderAsync(MusicFolder folder, Action<int> report, CancellationToken token) =>
        Task.Run(async () =>
        {
            var generation = Guid.NewGuid().ToString("N");
            var directories = new Stack<DirectoryInfo>();
            var batch = new List<FileInfo>(ScanBatchSize);
            directories.Push(new DirectoryInfo(folder.Path));
            var unreadable = 0;
            var count = 0;

            while (directories.TryPop(out var directory))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    foreach (var item in directory.EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        if (item is DirectoryInfo child && !child.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        {
                            directories.Push(child);
                        }
                        if (item is FileInfo file && AudioFiles.Supports(file.Name))
                        {
                            batch.Add(file);
                            if (batch.Count == ScanBatchSize)
                            {
                                await CommitBatchAsync().ConfigureAwait(false);
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    unreadable++;
                }
            }
            if (batch.Count > 0)
            {
                await CommitBatchAsync().ConfigureAwait(false);
            }
            if (unreadable == 0)
            {
                await ChangeAsync("DELETE FROM folder_tracks WHERE folder_id=$folder AND scan<>$scan", token,
                    ("$folder", folder.Id), ("$scan", generation)).ConfigureAwait(false);
            }
            return new FolderScan(count, unreadable);

            async Task CommitBatchAsync()
            {
                await WriteAsync((db, tx) =>
                {
                    using var upsert = PrepareTrackUpsert(db, tx, false);
                    using var membership = Sql(db, """
                        INSERT INTO folder_tracks(folder_id,track_id,scan) VALUES($folder,$track,$scan)
                        ON CONFLICT(folder_id,track_id) DO UPDATE SET scan=excluded.scan
                        """, tx, ("$folder", folder.Id), ("$track", 0L), ("$scan", generation));

                    foreach (var file in batch)
                    {
                        token.ThrowIfCancellationRequested();
                        membership.Parameters["$track"].Value = UpsertTrack(upsert, file);
                        membership.ExecuteNonQuery();
                    }
                    return 0;
                }, token).ConfigureAwait(false);
                count += batch.Count;
                batch.Clear();
                report(count);
            }
        }, token);

    internal async Task EnrichAsync(Action<int> report, CancellationToken token)
    {
        var total = 0;
        while (true)
        {
            var pending = await ReadAsync(db =>
            {
                using var command = Sql(db, """
                    SELECT id,path,stamp FROM tracks WHERE tagged=0 ORDER BY id LIMIT $size
                    """, null, ("$size", MetadataBatchSize));
                using var reader = command.ExecuteReader();
                var rows = new List<(long Id, string Path, long Stamp)>();
                while (reader.Read())
                {
                    rows.Add((reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2)));
                }
                return rows;
            }, token).ConfigureAwait(false);
            if (pending.Count == 0)
            {
                return;
            }

            var tags = await Task.Run(() => pending.Select(file =>
            {
                token.ThrowIfCancellationRequested();
                return (file.Id, file.Stamp, Tags: AudioFiles.ReadTags(file.Path));
            }).ToArray(), token).ConfigureAwait(false);

            await WriteAsync((db, tx) =>
            {
                using var command = PrepareTrackTagUpdate(db, tx);
                foreach (var (id, stamp, tag) in tags)
                {
                    token.ThrowIfCancellationRequested();
                    UpdateTrackTags(command, id, stamp, tag);
                }
                return 0;
            }, token).ConfigureAwait(false);
            total += tags.Length;
            report(total);
        }
    }

    internal async Task<Track> GetOrAddFileTrackAsync(string path, CancellationToken token)
    {
        var (file, tags) = await Task.Run(() =>
        {
            var source = new FileInfo(path);
            if (!AudioFiles.Supports(source.Name))
            {
                throw new NotSupportedException($"Music Vault does not support the audio format of “{source.Name}”.");
            }
            if (!source.Exists)
            {
                throw new FileNotFoundException($"Could not open “{source.FullName}”. Check that the file exists and is accessible.");
            }
            return (source, AudioFiles.ReadTags(source.FullName));
        }, token).ConfigureAwait(false);

        var id = await WriteAsync((db, tx) =>
        {
            using var upsert = PrepareTrackUpsert(db, tx, imported: false);
            var trackId = UpsertTrack(upsert, file);
            using var update = PrepareTrackTagUpdate(db, tx);
            UpdateTrackTags(update, trackId, file.LastWriteTimeUtc.Ticks, tags);
            return trackId;
        }, token).ConfigureAwait(false);

        return await FindTrackAsync(id, token).ConfigureAwait(false)
            ?? throw new IOException($"Could not load “{file.FullName}” into the queue.");
    }

    private static SqliteCommand PrepareTrackTagUpdate(SqliteConnection db, SqliteTransaction tx) => Sql(db, """
        UPDATE tracks SET title=$title,artist=$artist,album=$album,album_artist=$albumArtist,
            disc=$disc,track_number=$number,duration=$duration,tagged=1,
            has_album_art=($hasEmbeddedArtwork OR EXISTS (SELECT 1 FROM track_artwork WHERE track_id=tracks.id))
        WHERE id=$id AND stamp=$stamp
        """, tx, ("$title", ""), ("$artist", ""), ("$album", ""), ("$albumArtist", ""),
        ("$disc", 0), ("$number", 0), ("$duration", 0d), ("$hasEmbeddedArtwork", false), ("$id", 0L), ("$stamp", 0L));

    private static void UpdateTrackTags(SqliteCommand command, long id, long stamp, TrackTags tag)
    {
        command.Parameters["$title"].Value = tag.Title;
        command.Parameters["$artist"].Value = tag.Artist;
        command.Parameters["$album"].Value = tag.Album;
        command.Parameters["$albumArtist"].Value = tag.AlbumArtist;
        command.Parameters["$disc"].Value = tag.Disc;
        command.Parameters["$number"].Value = tag.Number;
        command.Parameters["$duration"].Value = tag.Duration;
        command.Parameters["$hasEmbeddedArtwork"].Value = tag.HasEmbeddedArtwork;
        command.Parameters["$id"].Value = id;
        command.Parameters["$stamp"].Value = stamp;
        command.ExecuteNonQuery();
    }

    internal async Task<PlaylistImport> ImportAsync(string filePath, CancellationToken token)
    {
        filePath = Path.GetFullPath(filePath);
        var (files, skipped) = await Task.Run(() => ReadPlaylistFile(filePath, token), token).ConfigureAwait(false);
        return await WriteAsync((db, tx) =>
        {
            db.CreateCollation("vault_path", StringComparer.OrdinalIgnoreCase.Compare);
            using var existing = Sql(db, """
                SELECT id FROM playlists WHERE path=$path COLLATE vault_path ORDER BY id LIMIT 1
                """, tx, ("$path", filePath));
            var playlistId = existing.ExecuteScalar() is long id
                ? id
                : InsertPlaylist(db, tx, Path.GetFileNameWithoutExtension(filePath), "", filePath).Id;
            using var upsert = PrepareTrackUpsert(db, tx, true);
            var added = AppendTracks(db, tx, playlistId, files.Select(file => UpsertTrack(upsert, file)), token,
                skipDuplicates: true);
            return new PlaylistImport(playlistId, added, skipped);
        }, token).ConfigureAwait(false);
    }

    private static (List<FileInfo> Files, int Skipped) ReadPlaylistFile(string filePath, CancellationToken token)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(filePath, new UTF8Encoding(false, true));
        }
        catch (DecoderFallbackException)
        {
            lines = File.ReadAllLines(filePath, CodePagesEncodingProvider.Instance.GetEncoding(1252)!);
        }

        var files = new List<FileInfo>();
        var skipped = 0;
        var folder = Path.GetDirectoryName(filePath)!;
        foreach (var line in lines)
        {
            token.ThrowIfCancellationRequested();
            var value = line.Trim().Trim('"');
            if (value.Length == 0 || value.StartsWith('#'))
            {
                continue;
            }
            try
            {
                if (!Path.IsPathFullyQualified(value) && Uri.TryCreate(value, UriKind.Absolute, out var uri))
                {
                    value = uri.IsFile ? uri.LocalPath : "";
                }
                if (value.Length > 0 && AudioFiles.Supports(value))
                {
                    var file = new FileInfo(Path.GetFullPath(value.Replace('/', Path.DirectorySeparatorChar), folder));
                    if (file.Exists)
                    {
                        files.Add(file);
                        continue;
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
            {
                // Invalid and missing paths are summarized by the importer.
            }
            skipped++;
        }
        return (files, skipped);
    }

    private static SqliteCommand PrepareTrackUpsert(SqliteConnection db, SqliteTransaction tx, bool imported) =>
        Sql(db, """
            INSERT INTO tracks(path,path_key,filename,stamp,title,artist,album,imported)
            VALUES($path,$key,$filename,$stamp,$title,$artist,$album,$imported)
            ON CONFLICT(path_key) DO UPDATE SET
                path=excluded.path, imported=MAX(tracks.imported,excluded.imported),
                stamp=excluded.stamp,
                tagged=CASE WHEN tracks.stamp=excluded.stamp THEN tracks.tagged ELSE 0 END
            RETURNING id
            """, tx, ("$path", ""), ("$key", ""), ("$filename", ""), ("$stamp", 0L),
            ("$title", ""), ("$artist", ""), ("$album", ""), ("$imported", imported));

    private static long UpsertTrack(SqliteCommand command, FileInfo file)
    {
        var tags = AudioFiles.FromFileName(file.Name);
        command.Parameters["$path"].Value = file.FullName;
        command.Parameters["$key"].Value = file.FullName.ToUpperInvariant();
        command.Parameters["$filename"].Value = file.Name;
        command.Parameters["$stamp"].Value = file.LastWriteTimeUtc.Ticks;
        command.Parameters["$title"].Value = tags.Title;
        command.Parameters["$artist"].Value = tags.Artist;
        command.Parameters["$album"].Value = tags.Album;
        return (long)command.ExecuteScalar()!;
    }
}
