/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace MusicVault;

internal sealed partial class CatalogStore
{
    // A field name counts only at the start of a word, so values such as "Mission: Impossible" stay whole.
    [GeneratedRegex(@"(?<!\S)(song|artist|album|exact)\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SearchField();

    private const string TrackFields = """
        t.id,t.path,t.stamp,t.title,t.artist,t.album,t.album_artist,t.disc,t.track_number,t.duration,t.favorite,t.pinned,
        (SELECT revision FROM track_artwork WHERE track_id=t.id) AS artwork_revision,t.has_album_art
        """;

    private const string Matches = """
        (t.title LIKE $search ESCAPE '\' OR t.artist LIKE $search ESCAPE '\' OR t.album LIKE $search ESCAPE '\'
         OR t.album_artist LIKE $search ESCAPE '\' OR t.filename LIKE $search ESCAPE '\')
        """;

    private const string UnicodeMatches = """
        (vault_contains(t.title,$search) OR vault_contains(t.artist,$search) OR vault_contains(t.album,$search)
         OR vault_contains(t.album_artist,$search) OR vault_contains(t.filename,$search))
        """;

    private const string AlbumOrder = "t.disc, CASE WHEN t.track_number=0 THEN 2147483647 ELSE t.track_number END, t.title COLLATE NOCASE,t.id";

    // Superseded searches return no page so routine cancellation doesn't throw under the debugger.
    internal Task<CatalogPage?> PageAsync(CatalogQuery query, int skip, int size, CancellationToken token) => Task.Run<CatalogPage?>(() =>
    {
        if (token.IsCancellationRequested)
        {
            return null;
        }

        using var db = Open();
        var rows = query.View == CatalogView.Albums
            ? ReadAlbums(db, query.Search, false, skip, size + 1, token).Cast<LibraryEntry>().ToList()
            : ReadTracks(db, query, skip, size + 1, token).Cast<LibraryEntry>().ToList();
        if (token.IsCancellationRequested)
        {
            return null;
        }

        var hasNext = rows.Count > size;
        if (hasNext)
        {
            rows.RemoveAt(size);
        }
        return new CatalogPage(rows, hasNext);
    });

    internal Task<IReadOnlyList<Track>> TracksAsync(CatalogQuery query, CancellationToken token) =>
        ReadAsync<IReadOnlyList<Track>>(db =>
        {
            var tracks = ReadTracks(db, query, 0, -1, token);
            token.ThrowIfCancellationRequested();
            return tracks;
        }, token);

    internal Task<(List<Track> Tracks, int? CurrentIndex)> LoadQueueAsync(CancellationToken token) => ReadAsync(db =>
    {
        using var command = Sql(db, $"""
            SELECT {TrackFields},0,0,q.is_current
            FROM queue q JOIN track_details t ON t.id=q.track_id
            ORDER BY q.position
            """);
        using var reader = command.ExecuteReader();
        var currentColumn = reader.GetOrdinal("is_current");
        var tracks = new List<Track>();
        int? currentIndex = null;
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (reader.GetBoolean(currentColumn))
            {
                currentIndex = tracks.Count;
            }
            tracks.Add(ReadTrack(reader));
        }
        return (tracks, currentIndex);
    }, token);

    internal Task<Track?> FindTrackAsync(long id, CancellationToken token) =>
        ReadAsync(db => FindTrack(db, id), token);

    private Track? FindTrack(SqliteConnection db, long id, SqliteTransaction? transaction = null)
    {
        using var command = Sql(db, $"SELECT {TrackFields},0,0 FROM track_details t WHERE id=$id", transaction, ("$id", id));
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadTrack(reader) : null;
    }

    internal Task<HomeLibrary> HomeAsync(int recentLimit, CancellationToken token) => ReadAsync(db =>
    {
        using var count = Sql(db, "SELECT count(*) FROM catalog");
        var total = Convert.ToInt32(count.ExecuteScalar());
        var pinnedTracks = ReadShelf(db, "t.pinned=1 ORDER BY t.title COLLATE NOCASE,t.id", -1, token);
        var pinnedAlbums = ReadAlbums(db, "", true, 0, -1, token);
        var recent = ReadShelf(db, "t.last_played IS NOT NULL ORDER BY t.last_played DESC,t.id", recentLimit, token);
        token.ThrowIfCancellationRequested();
        return new HomeLibrary(total, pinnedTracks, pinnedAlbums, recent);
    }, token);

    private List<Track> ReadTracks(SqliteConnection db, CatalogQuery query, int skip, int limit, CancellationToken token,
        SqliteTransaction? transaction = null)
    {
        var table = "catalog t";
        var filter = "1";
        var order = "t.title COLLATE NOCASE,t.artist COLLATE NOCASE,t.id";
        var positions = "0,0";
        var parameters = new List<(string, object)> { ("$skip", skip), ("$limit", limit) };
        switch (query.View)
        {
            case CatalogView.AllTracks:
                table = "track_details t";
                break;
            case CatalogView.Playlist:
                table = """
                    (SELECT id,track_id,position,ROW_NUMBER() OVER (ORDER BY position,id) AS number
                     FROM playlist_entries WHERE playlist_id=$playlist) e JOIN track_details t ON t.id=e.track_id
                    """;
                positions = "e.id,e.number";
                order = "e.position,e.id";
                parameters.Add(("$playlist", query.Playlist!.Id));
                break;
            case CatalogView.Album:
                filter = "t.album=$album COLLATE NOCASE AND t.album_artist=$artist COLLATE NOCASE";
                order = AlbumOrder;
                positions = "0,t.track_number";
                parameters.Add(("$album", query.Album!.Title));
                parameters.Add(("$artist", query.Album.Artist));
                break;
            case CatalogView.Favorites:
                filter = "t.favorite=1";
                break;
        }
        if (query.Search.Length > 0)
        {
            var (match, values) = PrepareSearch(db, query.Search);
            if (match.Length > 0)
            {
                filter += " AND " + match;
                parameters.AddRange(values);
            }
        }
        using var command = Sql(db, $"""
            SELECT {TrackFields},{positions} FROM {table} WHERE {filter}
            ORDER BY {order} LIMIT $limit OFFSET $skip
            """, transaction, parameters.ToArray());
        return ReadTrackRows(command, token);
    }

    private List<Album> ReadAlbums(SqliteConnection db, string search, bool pinned, int skip, int limit, CancellationToken token)
    {
        var (match, values) = PrepareSearch(db, search);
        var searchClause = match.Length > 0 ? $"HAVING MAX({match})=1" : "";
        var pinClause = pinned ? """
            AND EXISTS (SELECT 1 FROM album_pins WHERE title=t.album COLLATE NOCASE AND artist=t.album_artist COLLATE NOCASE)
            """ : "";
        using var command = Sql(db, $"""
            WITH albums AS (
                SELECT t.album AS title,t.album_artist AS artist,
                    COALESCE(MIN(CASE WHEN t.plays>0 THEN t.id END),MIN(t.id)) AS cover_id,COUNT(*) AS track_count
                FROM catalog t WHERE t.album<>'' {pinClause}
                GROUP BY t.album COLLATE NOCASE,t.album_artist COLLATE NOCASE
                {searchClause}
            )
            SELECT {TrackFields},0,0,a.title,a.artist,a.track_count,p.title IS NOT NULL
            FROM albums a JOIN track_details t ON t.id=a.cover_id
            LEFT JOIN album_pins p ON p.title=a.title COLLATE NOCASE AND p.artist=a.artist COLLATE NOCASE
            ORDER BY a.title COLLATE NOCASE,a.artist COLLATE NOCASE,a.cover_id LIMIT $limit OFFSET $skip
            """, null, [.. values, ("$skip", skip), ("$limit", limit)]);
        using var reader = command.ExecuteReader();
        var result = new List<Album>();
        while (!token.IsCancellationRequested && reader.Read())
        {
            result.Add(new(reader.GetString(16), reader.GetString(17), ReadTrack(reader), reader.GetInt32(18), reader.GetBoolean(19)));
        }
        return result;
    }

    private List<Track> ReadShelf(SqliteConnection db, string filter, int limit, CancellationToken token)
    {
        using var command = Sql(db, $"SELECT {TrackFields},0,0 FROM catalog t WHERE {filter} LIMIT $limit", null, ("$limit", limit));
        return ReadTrackRows(command, token);
    }

    private List<Track> ReadTrackRows(SqliteCommand command, CancellationToken token)
    {
        using var reader = command.ExecuteReader();
        var result = new List<Track>();
        while (!token.IsCancellationRequested && reader.Read())
        {
            result.Add(ReadTrack(reader));
        }
        return result;
    }

    private Track ReadTrack(SqliteDataReader reader) => new(
        reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2), reader.GetString(3), reader.GetString(4),
        reader.GetString(5), reader.GetString(6), reader.GetInt32(7), reader.GetInt32(8), reader.GetDouble(9),
        reader.GetBoolean(10), reader.GetBoolean(11), reader.GetInt64(14), reader.GetInt32(15))
    {
        CustomArtwork = reader.IsDBNull(12) ? null : (this, reader.GetInt64(12)),
        HasAlbumArt = reader.GetBoolean(13)
    };

    // Each field term must match the same track. Text before the first field name searches every field.
    private static (string Match, List<(string, object)> Parameters) PrepareSearch(SqliteConnection db, string text)
    {
        var fields = SearchField().Matches(text);
        var terms = new List<(string Field, string Text)>
        {
            ("", text[..(fields.Count > 0 ? fields[0].Index : text.Length)])
        };
        for (var i = 0; i < fields.Count; i++)
        {
            var start = fields[i].Index + fields[i].Length;
            var end = i + 1 < fields.Count ? fields[i + 1].Index : text.Length;
            terms.Add((fields[i].Groups[1].Value.ToUpperInvariant(), text[start..end]));
        }

        var matches = new List<string>();
        var parameters = new List<(string, object)>();
        foreach (var (field, raw) in terms)
        {
            var term = raw.Trim();
            // A field name with nothing after it yet is ignored while the user is still typing.
            if (term.Length == 0)
            {
                continue;
            }
            var name = "$search" + parameters.Count;
            var (match, value) = PrepareTerm(db, field, term);
            matches.Add(match.Replace("$search", name));
            parameters.Add((name, value));
        }
        return (string.Join(" AND ", matches), parameters);
    }

    private static (string Match, string Value) PrepareTerm(SqliteConnection db, string field, string text)
    {
        var column = field switch
        {
            "SONG" => "t.title",
            "ARTIST" => "t.artist",
            "ALBUM" => "t.album",
            _ => null
        };
        if (field == "EXACT")
        {
            db.CreateCollation("vault_exact", StringComparer.OrdinalIgnoreCase.Compare);
            return ("""
                (t.title=$search COLLATE vault_exact OR t.artist=$search COLLATE vault_exact OR t.album=$search COLLATE vault_exact)
                """, text);
        }
        if (text.All(char.IsAscii))
        {
            var match = column is null ? Matches : $"""{column} LIKE $search ESCAPE '\'""";
            return (match, "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%");
        }
        // SQLite's built-in LIKE folds ASCII case. Use ordinal folding for non-ASCII queries.
        db.CreateFunction<string, string, bool>("vault_contains",
            (value, term) => value.Contains(term, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
        return (column is null ? UnicodeMatches : $"vault_contains({column},$search)", text);
    }
}
