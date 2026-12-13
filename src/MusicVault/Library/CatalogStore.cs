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
using System.Windows.Media.Imaging;
using Microsoft.Data.Sqlite;

namespace MusicVault;

internal sealed partial class CatalogStore(string databasePath)
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        ForeignKeys = true,
        DefaultTimeout = 5
    }.ToString();

    internal string QueryEditorConnectionString => new SqliteConnectionStringBuilder(_connectionString)
    {
        Mode = SqliteOpenMode.ReadWrite
    }.ToString();

    /// <summary>
    /// Writes a standalone SQLite snapshot of the live catalog, including committed WAL changes.
    /// </summary>
    /// <param name="destinationPath">The path to the new snapshot file.</param>
    internal void WriteSnapshot(string destinationPath)
    {
        using var source = new SqliteConnection(QueryEditorConnectionString);
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Pooling = false
        }.ToString());
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }

    internal Task InitializeAsync(CancellationToken token) => Task.Run(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        using var connection = Open();
        using var command = Sql(connection, Schema);
        command.ExecuteNonQuery();

        using var tx = connection.BeginTransaction();
        EnsureColumns(connection, tx, "playlists", PlaylistColumns);
        var trackNumberAdded = EnsureColumns(connection, tx, "tracks", [("edit_track_number", "INTEGER")]);
        var artworkAdded = EnsureColumns(connection, tx, "tracks",
            [("has_album_art", "INTEGER NOT NULL DEFAULT 0 CHECK (has_album_art IN (0,1))")]);
        var discAdded = EnsureColumns(connection, tx, "tracks", [("edit_disc", "INTEGER")]);
        if (artworkAdded)
        {
            // Requeue existing metadata so the index can backfill embedded artwork.
            using var backfill = Sql(connection, """
                UPDATE tracks SET tagged=0,has_album_art=EXISTS (SELECT 1 FROM track_artwork WHERE track_id=tracks.id)
                """, tx);
            backfill.ExecuteNonQuery();
        }
        if (trackNumberAdded || artworkAdded || discAdded)
        {
            using var dropViews = Sql(connection, "DROP VIEW IF EXISTS catalog; DROP VIEW IF EXISTS track_details;", tx);
            dropViews.ExecuteNonQuery();
        }
        using var views = Sql(connection, CatalogViews, tx);
        views.ExecuteNonQuery();
        tx.Commit();
    }, token);

    private static bool EnsureColumns(SqliteConnection connection, SqliteTransaction tx, string table,
        (string Name, string Definition)[] requiredColumns)
    {
        using var columns = Sql(connection, $"PRAGMA table_info({table})", tx);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var reader = columns.ExecuteReader())
        {
            while (reader.Read())
            {
                existing.Add(reader.GetString(1));
            }
        }
        var changed = false;
        foreach (var (name, definition) in requiredColumns)
        {
            if (!existing.Contains(name))
            {
                using var add = Sql(connection, $"ALTER TABLE {table} ADD COLUMN {name} {definition}", tx);
                add.ExecuteNonQuery();
                changed = true;
            }
        }
        return changed;
    }

    private static readonly (string Name, string Definition)[] PlaylistColumns =
        [("filename", "TEXT"), ("path", "TEXT"), ("plays", "INTEGER NOT NULL DEFAULT 0"), ("last_played", "INTEGER")];

    private const string Schema = """
        PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS folders (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            path TEXT NOT NULL UNIQUE
        );
        CREATE TABLE IF NOT EXISTS tracks (
            id INTEGER PRIMARY KEY, path TEXT NOT NULL, path_key TEXT NOT NULL UNIQUE,
            filename TEXT NOT NULL, stamp INTEGER NOT NULL,
            title TEXT NOT NULL, artist TEXT NOT NULL, album TEXT NOT NULL, album_artist TEXT NOT NULL DEFAULT '',
            disc INTEGER NOT NULL DEFAULT 0, track_number INTEGER NOT NULL DEFAULT 0, duration REAL NOT NULL DEFAULT 0,
            edit_title TEXT, edit_artist TEXT, edit_album TEXT, edit_album_artist TEXT,
            tagged INTEGER NOT NULL DEFAULT 0, imported INTEGER NOT NULL DEFAULT 0,
            favorite INTEGER NOT NULL DEFAULT 0, pinned INTEGER NOT NULL DEFAULT 0,
            last_played INTEGER, plays INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE IF NOT EXISTS chord_sheets (
            id INTEGER PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL, source TEXT NOT NULL,
            format INTEGER NOT NULL, semitones INTEGER NOT NULL, flats INTEGER NOT NULL,
            sections INTEGER NOT NULL, comments INTEGER NOT NULL,
            created TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, modified TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
        );
        CREATE TABLE IF NOT EXISTS track_chord_sheets (
            track_id INTEGER NOT NULL REFERENCES tracks(id) ON DELETE CASCADE,
            sheet_id INTEGER NOT NULL REFERENCES chord_sheets(id) ON DELETE CASCADE,
            PRIMARY KEY(track_id, sheet_id)
        );
        CREATE INDEX IF NOT EXISTS ix_chord_sheets_links ON track_chord_sheets(sheet_id);
        CREATE TABLE IF NOT EXISTS folder_tracks (
            folder_id INTEGER NOT NULL REFERENCES folders(id) ON DELETE CASCADE,
            track_id INTEGER NOT NULL REFERENCES tracks(id),
            scan TEXT NOT NULL,
            PRIMARY KEY (folder_id, track_id)
        );
        CREATE TABLE IF NOT EXISTS track_artwork (
            track_id INTEGER PRIMARY KEY REFERENCES tracks(id) ON DELETE CASCADE,
            revision INTEGER NOT NULL,
            image BLOB NOT NULL
        );
        CREATE TABLE IF NOT EXISTS audit (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            old_value TEXT NOT NULL CHECK (json_valid(old_value)),
            new_value TEXT NOT NULL CHECK (json_valid(new_value))
        );
        CREATE INDEX IF NOT EXISTS folder_tracks_track ON folder_tracks(track_id);
        CREATE INDEX IF NOT EXISTS tracks_pending ON tracks(id) WHERE tagged=0;
        CREATE INDEX IF NOT EXISTS tracks_recent ON tracks(last_played DESC) WHERE last_played IS NOT NULL;
        CREATE INDEX IF NOT EXISTS tracks_title ON tracks(COALESCE(edit_title,title) COLLATE NOCASE,
            COALESCE(edit_artist,artist) COLLATE NOCASE,id);
        CREATE TABLE IF NOT EXISTS queue (
            position INTEGER PRIMARY KEY,
            track_id INTEGER NOT NULL REFERENCES tracks(id) ON DELETE CASCADE,
            is_current INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS playlists (
            id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, description TEXT NOT NULL DEFAULT ''
        );
        CREATE TABLE IF NOT EXISTS playlist_entries (
            id INTEGER PRIMARY KEY AUTOINCREMENT, playlist_id INTEGER NOT NULL REFERENCES playlists(id) ON DELETE CASCADE,
            track_id INTEGER NOT NULL REFERENCES tracks(id), position INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS playlist_order ON playlist_entries(playlist_id, position, id);
        CREATE INDEX IF NOT EXISTS playlist_track ON playlist_entries(playlist_id, track_id);
        CREATE TABLE IF NOT EXISTS artists (
            id INTEGER PRIMARY KEY,
            name TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS albums (
            id INTEGER PRIMARY KEY,
            artist_id INTEGER NOT NULL REFERENCES artists(id),
            title TEXT NOT NULL,
            release_year INTEGER CHECK (release_year BETWEEN 1 AND 9999)
        );
        CREATE INDEX IF NOT EXISTS albums_artist ON albums(artist_id);
        CREATE TABLE IF NOT EXISTS album_pins (
            title TEXT NOT NULL COLLATE NOCASE, artist TEXT NOT NULL COLLATE NOCASE,
            PRIMARY KEY (title, artist)
        );
        """;

    private const string CatalogViews = """
        CREATE VIEW IF NOT EXISTS track_details AS
            SELECT id, path, filename, stamp, COALESCE(edit_title,title) AS title,
                   COALESCE(edit_artist,artist) AS artist, COALESCE(edit_album,album) AS album,
                   COALESCE(edit_album_artist,NULLIF(album_artist,''),edit_artist,artist) AS album_artist,
                   COALESCE(edit_disc,disc) AS disc, COALESCE(edit_track_number,track_number) AS track_number,
                   duration, favorite, pinned, last_played, plays, tagged, imported, has_album_art
            FROM tracks;
        CREATE VIEW IF NOT EXISTS catalog AS
            SELECT t.* FROM track_details t WHERE imported=1
                OR EXISTS (SELECT 1 FROM folder_tracks WHERE track_id=t.id);
        """;

    internal void SaveQueue(IReadOnlyList<long> trackIds, int currentIndex)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var clear = Sql(db, "DELETE FROM queue", tx);
        clear.ExecuteNonQuery();

        using var insert = Sql(db, "INSERT INTO queue(position, track_id, is_current) VALUES($position, $track, $current)",
            tx, ("$position", 0), ("$track", 0L), ("$current", false));
        for (var index = 0; index < trackIds.Count; index++)
        {
            insert.Parameters["$position"].Value = index;
            insert.Parameters["$track"].Value = trackIds[index];
            insert.Parameters["$current"].Value = index == currentIndex;
            insert.ExecuteNonQuery();
        }
        tx.Commit();
    }

    internal Task<IReadOnlyList<MusicFolder>> FoldersAsync(CancellationToken token) => ReadAsync<IReadOnlyList<MusicFolder>>(db =>
    {
        using var command = Sql(db, "SELECT id, path FROM folders ORDER BY path COLLATE NOCASE");
        using var reader = command.ExecuteReader();
        var folders = new List<MusicFolder>();
        while (reader.Read())
        {
            folders.Add(new(reader.GetInt64(0), reader.GetString(1)));
        }
        return folders;
    }, token);

    internal Task<MusicFolder> AddFolderAsync(string path, CancellationToken token) => WriteAsync((db, tx) =>
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        using var lookup = Sql(db, "SELECT id, path FROM folders", tx);
        using (var reader = lookup.ExecuteReader())
        {
            while (reader.Read())
            {
                if (path.Equals(reader.GetString(1), StringComparison.OrdinalIgnoreCase))
                {
                    return new MusicFolder(reader.GetInt64(0), reader.GetString(1));
                }
            }
        }
        using var add = Sql(db, "INSERT INTO folders(path) VALUES($path) RETURNING id", tx, ("$path", path));
        return new MusicFolder((long)add.ExecuteScalar()!, path);
    }, token);

    internal Task RemoveFolderAsync(long id, CancellationToken token) =>
        ChangeAsync("DELETE FROM folders WHERE id=$id", token, ("$id", id));

    internal Task SaveTrackArtworkAsync(Track track, byte[] image, CancellationToken token) =>
        ChangeAsync("""
            INSERT INTO track_artwork(track_id,revision,image) VALUES($id,1,$image)
            ON CONFLICT(track_id) DO UPDATE SET revision=revision+1,image=excluded.image;
            UPDATE tracks SET has_album_art=1 WHERE id=$id;
            """, token, ("$id", track.Id), ("$image", image));

    internal byte[]? ReadTrackArtwork(long id, long revision)
    {
        using var db = Open();
        using var command = Sql(db, "SELECT image FROM track_artwork WHERE track_id=$id AND revision=$revision",
            null, ("$id", id), ("$revision", revision));
        return command.ExecuteScalar() as byte[];
    }

    internal Task<IReadOnlyList<Playlist>> PlaylistsAsync(CancellationToken token) => ReadAsync<IReadOnlyList<Playlist>>(db =>
    {
        using var command = Sql(db, """
            SELECT p.id,p.name,p.description, (SELECT count(*) FROM playlist_entries WHERE playlist_id=p.id),
                   p.last_played,p.plays,p.path
            FROM playlists p ORDER BY name COLLATE NOCASE,p.id
            """);
        using var reader = command.ExecuteReader();
        var playlists = new List<Playlist>();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            var playlist = new Playlist(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3))
            {
                LastPlayed = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                PlayCount = reader.GetInt64(5),
                FilePath = reader.IsDBNull(6) ? null : reader.GetString(6)
            };
            var cover = new FileInfo(PlaylistCoverPath(playlist.Id));
            playlists.Add(cover.Exists ? playlist with { CoverPath = cover.FullName, CoverStamp = cover.LastWriteTimeUtc.Ticks } : playlist);
        }
        return playlists;
    }, token);

    internal Task<Playlist> CreatePlaylistAsync(string name, string description, CancellationToken token) =>
        WriteAsync((db, tx) => InsertPlaylist(db, tx, name, description), token);

    internal Task EditPlaylistAsync(Playlist playlist, string name, string description, CancellationToken token) =>
        ChangeAsync("UPDATE playlists SET name=$name,description=$description WHERE id=$id", token,
            ("$name", name), ("$description", description), ("$id", playlist.Id));

    internal async Task DeletePlaylistAsync(Playlist playlist, CancellationToken token)
    {
        await ChangeAsync("DELETE FROM playlists WHERE id=$id", token, ("$id", playlist.Id)).ConfigureAwait(false);
        TryDeleteCover(PlaylistCoverPath(playlist.Id));
    }

    internal Task SavePlaylistCoverAsync(Playlist playlist, string source, CancellationToken token) => Task.Run(() =>
    {
        BitmapSource image;
        using (var input = File.OpenRead(source))
        {
            image = ArtworkCache.Decode(input);
        }
        SavePlaylistCover(playlist, image, token);
    }, token);

    internal Task SavePlaylistCoverAsync(Playlist playlist, BitmapSource image, CancellationToken token) =>
        Task.Run(() => SavePlaylistCover(playlist, image, token), token);

    private void SavePlaylistCover(Playlist playlist, BitmapSource image, CancellationToken token)
    {
        var path = PlaylistCoverPath(playlist.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = File.Create(temporary))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(output);
            }
            token.ThrowIfCancellationRequested();
            using var db = Open();
            using var tx = db.BeginTransaction();
            using var exists = Sql(db, "SELECT 1 FROM playlists WHERE id=$id", tx, ("$id", playlist.Id));
            if (exists.ExecuteScalar() is null)
            {
                throw new InvalidOperationException("The playlist no longer exists.");
            }
            File.Move(temporary, path, overwrite: true);
            tx.Commit();
        }
        finally
        {
            TryDeleteCover(temporary);
        }
    }

    private string PlaylistCoverPath(long id) => Path.Combine(Path.GetDirectoryName(databasePath)!, "Playlist Covers",
        FormattableString.Invariant($"{id}.png"));

    private static void TryDeleteCover(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Music Vault could not remove playlist artwork {0}: {1}", path, ex.Message);
        }
    }

    internal Task<int> AddToPlaylistAsync(Playlist playlist, IReadOnlyList<Track> tracks, CancellationToken token) =>
        WriteAsync((db, tx) => AppendTracks(db, tx, playlist.Id, tracks.Select(track => track.Id), token,
            skipDuplicates: true), token);

    internal Task RemovePlaylistEntryAsync(Playlist playlist, Track track, CancellationToken token) =>
        ChangeAsync("DELETE FROM playlist_entries WHERE playlist_id=$playlist AND id=$id", token,
            ("$playlist", playlist.Id), ("$id", track.PlaylistEntryId));

    internal Task MoveEntryAsync(Playlist playlist, Track track, Track target, bool after, CancellationToken token) =>
        WriteAsync((db, tx) =>
        {
            using var select = Sql(db, "SELECT id FROM playlist_entries WHERE playlist_id=$playlist ORDER BY position,id",
                tx, ("$playlist", playlist.Id));
            var order = new List<long>();
            using (var reader = select.ExecuteReader())
            {
                while (reader.Read())
                {
                    order.Add(reader.GetInt64(0));
                }
            }
            if (track.PlaylistEntryId == target.PlaylistEntryId || !order.Remove(track.PlaylistEntryId))
            {
                return 0;
            }
            var targetIndex = order.IndexOf(target.PlaylistEntryId);
            if (targetIndex < 0)
            {
                return 0;
            }
            order.Insert(targetIndex + (after ? 1 : 0), track.PlaylistEntryId);
            using var update = Sql(db, "UPDATE playlist_entries SET position=$position WHERE id=$id", tx,
                ("$position", 0), ("$id", 0L));
            for (var i = 0; i < order.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                update.Parameters[0].Value = i + 1;
                update.Parameters[1].Value = order[i];
                update.ExecuteNonQuery();
            }
            return 0;
        }, token);

    internal Task ToggleFavoriteAsync(long trackId, CancellationToken token) =>
        ChangeAsync("UPDATE tracks SET favorite=1-favorite WHERE id=$id", token, ("$id", trackId));

    internal Task<HashSet<long>> SetPlaylistFavoritesAsync(Playlist playlist, bool favorite, CancellationToken token) =>
        WriteAsync((db, tx) =>
        {
            using var update = Sql(db, """
                UPDATE tracks SET favorite=$favorite
                WHERE id IN (SELECT track_id FROM playlist_entries WHERE playlist_id=$playlist)
                RETURNING id
                """, tx, ("$favorite", favorite), ("$playlist", playlist.Id));
            using var reader = update.ExecuteReader();
            var ids = new HashSet<long>();
            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();
                ids.Add(reader.GetInt64(0));
            }
            return ids;
        }, token);

    internal Task<bool> TogglePinAsync(LibraryEntry item, CancellationToken token)
    {
        if (item is Track track)
        {
            return WriteAsync((db, tx) =>
            {
                using var update = Sql(db, "UPDATE tracks SET pinned=1-pinned WHERE id=$id RETURNING pinned",
                    tx, ("$id", track.Id));
                return Convert.ToBoolean(update.ExecuteScalar());
            }, token);
        }

        return WriteAsync((db, tx) =>
        {
            using var remove = Sql(db, "DELETE FROM album_pins WHERE title=$title AND artist=$artist", tx,
                ("$title", item.Title), ("$artist", item.Artist));
            if (remove.ExecuteNonQuery() > 0)
            {
                return false;
            }
            using var add = Sql(db, "INSERT INTO album_pins(title,artist) VALUES($title,$artist)", tx,
                ("$title", item.Title), ("$artist", item.Artist));
            add.ExecuteNonQuery();
            return true;
        }, token);
    }

    internal Task RecordPlayAsync(Track track, CancellationToken token, long? playlistId = null) => WriteAsync((db, tx) =>
    {
        var time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using var updateTrack = Sql(db, "UPDATE tracks SET last_played=$time,plays=plays+1 WHERE id=$id", tx,
            ("$time", time), ("$id", track.Id));
        updateTrack.ExecuteNonQuery();
        if (playlistId is long id)
        {
            using var updatePlaylist = Sql(db, "UPDATE playlists SET last_played=$time,plays=plays+1 WHERE id=$id", tx,
                ("$time", time), ("$id", id));
            updatePlaylist.ExecuteNonQuery();
        }
        return 0;
    }, token);

    internal Task EditTrackAsync(Track track, TrackTags tags, CancellationToken token) =>
        ChangeAsync("""
            UPDATE tracks SET edit_title=COALESCE($title,edit_title),edit_artist=COALESCE($artist,edit_artist),
                edit_album=COALESCE($album,edit_album),edit_album_artist=COALESCE($albumArtist,edit_album_artist),
                edit_track_number=COALESCE($trackNumber,edit_track_number) WHERE id=$id
            """, token, ("$id", track.Id), ("$title", Override(track.Title, tags.Title)),
            ("$artist", Override(track.Artist, tags.Artist)), ("$album", Override(track.Album, tags.Album)),
            ("$albumArtist", Override(track.AlbumArtist, tags.AlbumArtist)),
            ("$trackNumber", track.TrackNumber == tags.Number ? DBNull.Value : tags.Number));

    private static object Override(string previous, string edited) => previous == edited ? DBNull.Value : edited;

    internal Task EditAlbumAsync(Album album, string title, string artist, CancellationToken token) => WriteAsync((db, tx) =>
    {
        using var tracks = Sql(db, """
            UPDATE tracks SET edit_album=$title,edit_album_artist=$artist
            WHERE id IN (SELECT id FROM catalog WHERE album=$oldTitle COLLATE NOCASE AND album_artist=$oldArtist COLLATE NOCASE)
            """, tx, ("$title", title), ("$artist", artist), ("$oldTitle", album.Title), ("$oldArtist", album.Artist));
        tracks.ExecuteNonQuery();
        using var remove = Sql(db, "DELETE FROM album_pins WHERE title=$title AND artist=$artist", tx,
            ("$title", album.Title), ("$artist", album.Artist));
        if (remove.ExecuteNonQuery() > 0)
        {
            using var add = Sql(db, "INSERT OR IGNORE INTO album_pins(title,artist) VALUES($title,$artist)", tx,
                ("$title", title), ("$artist", artist));
            add.ExecuteNonQuery();
        }
        return 0;
    }, token);

    private static Playlist InsertPlaylist(SqliteConnection db, SqliteTransaction tx, string name, string description,
        string? path = null)
    {
        using var command = Sql(db, """
            INSERT INTO playlists(name,description,filename,path) VALUES($name,$description,$filename,$path) RETURNING id
            """, tx, ("$name", name), ("$description", description),
            ("$filename", (object?)Path.GetFileName(path) ?? DBNull.Value), ("$path", (object?)path ?? DBNull.Value));
        return new((long)command.ExecuteScalar()!, name, description, 0) { FilePath = path };
    }

    private static int AppendTracks(SqliteConnection db, SqliteTransaction tx, long playlistId,
        IEnumerable<long> ids, CancellationToken token, bool skipDuplicates = false)
    {
        using var last = Sql(db, "SELECT COALESCE(MAX(position),0) FROM playlist_entries WHERE playlist_id=$id",
            tx, ("$id", playlistId));
        var position = (long)last.ExecuteScalar()!;
        var statement = skipDuplicates ? """
            INSERT INTO playlist_entries(playlist_id,track_id,position)
            SELECT $playlist,$id,$position
            WHERE NOT EXISTS (SELECT 1 FROM playlist_entries WHERE playlist_id=$playlist AND track_id=$id)
            """ : "INSERT INTO playlist_entries(playlist_id,track_id,position) VALUES($playlist,$id,$position)";
        using var insert = Sql(db, statement,
            tx, ("$playlist", playlistId), ("$id", 0L), ("$position", 0L));
        var added = 0;
        foreach (var id in ids)
        {
            token.ThrowIfCancellationRequested();
            insert.Parameters["$id"].Value = id;
            insert.Parameters["$position"].Value = position + added + 1;
            added += insert.ExecuteNonQuery();
        }
        return added;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private Task<T> ReadAsync<T>(Func<SqliteConnection, T> read, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        using var db = Open();
        return read(db);
    }, token);

    private Task<T> WriteAsync<T>(Func<SqliteConnection, SqliteTransaction, T> write, CancellationToken token) =>
        Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            using var db = Open();
            using var tx = db.BeginTransaction();
            var result = write(db, tx);
            token.ThrowIfCancellationRequested();
            tx.Commit();
            return result;
        }, token);

    private Task ChangeAsync(string statement, CancellationToken token, params (string, object)[] parameters) =>
        WriteAsync((db, tx) =>
        {
            using var command = Sql(db, statement, tx, parameters);
            return command.ExecuteNonQuery();
        }, token);

    private static SqliteCommand Sql(SqliteConnection db, string statement, SqliteTransaction? tx = null,
        params (string Name, object Value)[] parameters)
    {
        var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = statement;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }
        return command;
    }
}
