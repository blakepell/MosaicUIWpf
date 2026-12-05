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
using System.Text.Json;

namespace MusicVault;

internal sealed partial class CatalogStore
{
    internal void SaveScriptTrack(Track track, TrackEdits? edits, bool audit, CancellationToken token,
        long? stamp = null, TrackTagChange? fileChange = null, Action? replace = null)
    {
        token.ThrowIfCancellationRequested();
        using var db = Open();
        using var tx = db.BeginTransaction();
        var before = FindTrack(db, track.Id, tx);
        if (before is null || before.Path != track.Path)
        {
            throw new IOException("This track is no longer in the catalog. Search for it again.");
        }

        if (fileChange is not null)
        {
            using var pending = Sql(db, "SELECT stamp FROM tracks WHERE id=$id AND tagged=0", tx, ("$id", track.Id));
            if (pending.ExecuteScalar() is long pendingStamp)
            {
                // Index the original tags so an in-flight scan cannot apply a file-only edit to the catalog.
                using var index = PrepareTrackTagUpdate(db, tx);
                UpdateTrackTags(index, track.Id, pendingStamp, fileChange.OriginalMetadata);
                before = FindTrack(db, track.Id, tx)!;
            }
        }

        using var update = Sql(db, """
            UPDATE tracks SET edit_title=COALESCE($title,edit_title), edit_artist=COALESCE($artist,edit_artist),
                edit_album=COALESCE($album,edit_album), edit_album_artist=COALESCE($albumArtist,edit_album_artist),
                edit_disc=COALESCE($disc,edit_disc), edit_track_number=COALESCE($number,edit_track_number),
                stamp=COALESCE($stamp,stamp)
            WHERE id=$id
            """, tx, ("$id", track.Id), ("$title", DbValue(edits?.Title)), ("$artist", DbValue(edits?.Artist)),
            ("$album", DbValue(edits?.Album)), ("$albumArtist", DbValue(edits?.AlbumArtist)),
            ("$disc", DbValue(edits?.Disc)), ("$number", DbValue(edits?.TrackNumber)), ("$stamp", DbValue(stamp)));
        update.ExecuteNonQuery();

        if (audit)
        {
            var after = FindTrack(db, track.Id, tx)!;
            using var insert = Sql(db, "INSERT INTO audit(old_value,new_value) VALUES($before,$after)", tx,
                ("$before", Snapshot(before, fileChange?.Before)), ("$after", Snapshot(after, fileChange?.After)));
            insert.ExecuteNonQuery();
        }

        token.ThrowIfCancellationRequested();
        replace?.Invoke();
        tx.Commit();
    }

    private static object DbValue(object? value) => value ?? DBNull.Value;

    private static string Snapshot(Track track, TrackFileTags? fileTags) => JsonSerializer.Serialize(new
    {
        Track = new
        {
            track.Id, track.Path, track.Stamp, track.Title, track.Artist, track.Album, track.AlbumArtist,
            track.Disc, track.TrackNumber, track.Duration, track.IsFavorite, track.IsPinned, track.HasAlbumArt
        },
        FileTags = fileTags
    });
}
