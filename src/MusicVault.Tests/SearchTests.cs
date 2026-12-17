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
using Xunit;

namespace MusicVault.Tests;

public class SearchTests
{
    [Fact]
    public async Task FieldTermsNarrowResultsTogether()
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
                INSERT INTO tracks(id,path,path_key,filename,stamp,title,artist,album)
                VALUES(1,'1.mp3','1','1.mp3',1,'I Will','The Beatles','White Album'),
                      (2,'2.mp3','2','2.mp3',1,'Something','The Beatles','Abbey Road'),
                      (3,'3.mp3','3','3.mp3',1,'I Will','Radiohead','Hail to the Thief'),
                      (4,'4.mp3','4','4.mp3',1,'Mission: Impossible','Café Ensemble','Themes');
                UPDATE tracks SET imported=1;
                """;
            command.ExecuteNonQuery();

            async Task<long[]> Find(string search) =>
                (await store.TracksAsync(new CatalogQuery(CatalogView.AllTracks, search), default))
                .Select(t => t.Id).Order().ToArray();

            Assert.Equal(new[] { 1L }, await Find("artist:The Beatles song:I will"));
            Assert.Equal(new[] { 1L }, await Find("SONG: i will ARTIST: beatles"));
            Assert.Equal(new[] { 1L }, await Find("beatles song:I will"));
            Assert.Equal(new[] { 1L }, await Find("exact:I Will album:white"));
            Assert.Equal(new[] { 1L, 2L }, await Find("artist:The Beatles song:"));
            Assert.Equal(new[] { 1L, 3L }, await Find("I Will"));
            Assert.Equal(new[] { 4L }, await Find("Mission: Impossible"));
            Assert.Equal(new[] { 4L }, await Find("artist:CAFÉ song:mission: imp"));
            Assert.Empty(await Find("artist:Radiohead album:Abbey"));

            var albums = await store.PageAsync(new CatalogQuery(CatalogView.Albums, "artist:beatles song:I will"), 0, 10, default);
            Assert.Equal("White Album", Assert.IsType<Album>(Assert.Single(albums!.Entries)).Title);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(file);
        }
    }
}
