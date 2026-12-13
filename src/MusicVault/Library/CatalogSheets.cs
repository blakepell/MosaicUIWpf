/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using MusicVault.Chords;

namespace MusicVault;

public record SheetSummary(long Id, string Title, string Artist)
{
    public string Label => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Title} — {Artist}";
}

internal record Sheet(long Id, string Title, string Artist, string Source, SheetFormat Format,
    int Semitones = 0, bool Flats = false, bool Sections = true, bool Comments = true);

internal sealed partial class CatalogStore
{
    // One snapshot for all virtualized rows and the player, without loading sheet text.
    internal Task<ILookup<long, SheetSummary>> SheetLinksAsync() => ReadAsync(db =>
    {
        using var query = Sql(db, """
            SELECT l.track_id,s.id,s.title,s.artist
            FROM track_chord_sheets l JOIN chord_sheets s ON s.id=l.sheet_id
            ORDER BY s.title COLLATE NOCASE,s.artist COLLATE NOCASE,s.id
            """);
        using var rows = query.ExecuteReader();
        var links = new List<(long TrackId, SheetSummary Sheet)>();
        while (rows.Read())
            links.Add((rows.GetInt64(0), new(rows.GetInt64(1), rows.GetString(2), rows.GetString(3))));
        return links.ToLookup(link => link.TrackId, link => link.Sheet);
    }, default);

    internal Task<List<SheetSummary>> SheetsAsync(long? trackId = null) => ReadAsync(db =>
    {
        using var query = Sql(db, """
            SELECT id,title,artist FROM chord_sheets
            WHERE $track IS NULL OR id IN (SELECT sheet_id FROM track_chord_sheets WHERE track_id=$track)
            ORDER BY title COLLATE NOCASE,artist COLLATE NOCASE,id
            """, null, ("$track", (object?)trackId ?? DBNull.Value));
        using var rows = query.ExecuteReader();
        var sheets = new List<SheetSummary>();
        while (rows.Read()) sheets.Add(new(rows.GetInt64(0), rows.GetString(1), rows.GetString(2)));
        return sheets;
    }, default);

    internal Task<(Sheet Sheet, List<Track> Tracks)> LoadSheetAsync(long id) => ReadAsync(db =>
    {
        using var tx = db.BeginTransaction(deferred: true);
        using var query = Sql(db, """
            SELECT title,artist,source,format,semitones,flats,sections,comments FROM chord_sheets WHERE id=$id
            """, tx, ("$id", id));
        Sheet sheet;
        using (var row = query.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidOperationException("This sheet no longer exists.");
            sheet = new(id, row.GetString(0), row.GetString(1), row.GetString(2), (SheetFormat)row.GetInt32(3),
                row.GetInt32(4), row.GetBoolean(5), row.GetBoolean(6), row.GetBoolean(7));
        }
        using var links = Sql(db, $"""
            SELECT {TrackFields},0,0 FROM track_details t
            WHERE t.id IN (SELECT track_id FROM track_chord_sheets WHERE sheet_id=$id)
            ORDER BY t.title,t.id
            """, tx, ("$id", id));
        var tracks = new List<Track>();
        using var rows = links.ExecuteReader();
        while (rows.Read()) tracks.Add(ReadTrack(rows));
        return (sheet, tracks);
    }, default);

    internal Task<long> SaveSheetAsync(Sheet sheet, IReadOnlyCollection<long> tracks) => WriteAsync((db, tx) =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheet.Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(sheet.Source);
        using var save = Sql(db, sheet.Id == 0 ? """
            INSERT INTO chord_sheets(title,artist,source,format,semitones,flats,sections,comments)
            VALUES($title,$artist,$source,$format,$steps,$flats,$sections,$comments) RETURNING id
            """ : """
            UPDATE chord_sheets SET title=$title,artist=$artist,source=$source,format=$format,
                semitones=$steps,flats=$flats,sections=$sections,comments=$comments,modified=CURRENT_TIMESTAMP
            WHERE id=$id RETURNING id
            """, tx, ("$title", sheet.Title), ("$artist", sheet.Artist), ("$source", sheet.Source),
            ("$format", (int)sheet.Format), ("$steps", sheet.Semitones), ("$flats", sheet.Flats),
            ("$sections", sheet.Sections), ("$comments", sheet.Comments));
        if (sheet.Id != 0) save.Parameters.AddWithValue("$id", sheet.Id);
        if (save.ExecuteScalar() is not long id) throw new InvalidOperationException("This sheet no longer exists.");
        using var clear = Sql(db, "DELETE FROM track_chord_sheets WHERE sheet_id=$id", tx, ("$id", id));
        clear.ExecuteNonQuery();
        foreach (var track in tracks.Distinct())
        {
            using var add = Sql(db, "INSERT INTO track_chord_sheets(track_id,sheet_id) VALUES($track,$id)",
                tx, ("$track", track), ("$id", id));
            add.ExecuteNonQuery();
        }
        return id;
    }, default);

    internal Task SaveSheetViewAsync(Sheet sheet) => ChangeAsync("""
        UPDATE chord_sheets SET semitones=$steps,flats=$flats,sections=$sections,comments=$comments,
            modified=CURRENT_TIMESTAMP WHERE id=$id
        """, default, ("$steps", sheet.Semitones), ("$flats", sheet.Flats), ("$sections", sheet.Sections),
        ("$comments", sheet.Comments), ("$id", sheet.Id));

    internal Task DeleteSheetAsync(long id) =>
        ChangeAsync("DELETE FROM chord_sheets WHERE id=$id", default, ("$id", id));
}
