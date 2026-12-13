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
using Microsoft.Data.Sqlite;
using MusicVault.Chords;
using Xunit;

namespace MusicVault.Tests;

public class SheetCatalogTests
{
    [Fact]
    public async Task ExistingCatalogUpgradesAndLinksAreIndependent()
    {
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");
        var store = new CatalogStore(file);
        try
        {
            await store.InitializeAsync(default);
            using var db = new SqliteConnection(store.QueryEditorConnectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = """
                DROP TABLE track_chord_sheets;
                DROP TABLE chord_sheets;
                INSERT INTO tracks(id,path,path_key,filename,stamp,title,artist,album)
                VALUES(1,'one.mp3','one','one.mp3',1,'One','Artist','Album'),
                      (2,'two.mp3','two','two.mp3',1,'Two','Artist','Album');
                """;
            command.ExecuteNonQuery();
            await store.InitializeAsync(default);
            var sheet = new Sheet(0, "Song", "Artist", "C    G\nLyrics", SheetFormat.PlainText);
            long id = await store.SaveSheetAsync(sheet, []);
            Assert.Empty((await store.LoadSheetAsync(id)).Tracks);
            sheet = sheet with { Id = id };
            await store.SaveSheetAsync(sheet, [1, 2, 2]);
            long second = await store.SaveSheetAsync(sheet with { Id = 0, Title = "Alternate" }, [1]);
            Assert.Equal(2, (await store.SheetsAsync(1)).Count);
            var links = await store.SheetLinksAsync();
            Assert.Equal(new[] { second, id }, links[1].Select(s => s.Id));
            Assert.Equal(id, Assert.Single(links[2]).Id);
            Assert.Equal(2, (await store.LoadSheetAsync(id)).Tracks.Count);
            await Assert.ThrowsAsync<SqliteException>(() => store.SaveSheetAsync(sheet, [999]));
            Assert.Equal(2, (await store.LoadSheetAsync(id)).Tracks.Count);
            await store.SaveSheetAsync(sheet, [2]);
            Assert.Single(await store.SheetsAsync(1));
            sheet = sheet with { Semitones = -3, Flats = true, Sections = false };
            await store.SaveSheetViewAsync(sheet);
            await store.InitializeAsync(default);
            Assert.Equal(sheet, (await store.LoadSheetAsync(id)).Sheet);
            await store.DeleteSheetAsync(second);
            Assert.False((await store.SheetLinksAsync()).Contains(1));
            Assert.NotNull(await store.FindTrackAsync(1, default));
            command.CommandText = "DELETE FROM tracks WHERE id=2";
            command.ExecuteNonQuery();
            Assert.Empty((await store.LoadSheetAsync(id)).Tracks);
            Assert.Single(await store.SheetsAsync());
        }
        finally
        {
            using var pool = new SqliteConnection(store.QueryEditorConnectionString);
            SqliteConnection.ClearPool(pool);
            SqliteConnection.ClearPool(new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = file, ForeignKeys = true, DefaultTimeout = 5
            }.ToString()));
            File.Delete(file);
        }
    }
}
