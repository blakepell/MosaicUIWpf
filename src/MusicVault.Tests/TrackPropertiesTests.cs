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

public class TrackPropertiesTests
{
    [Theory]
    [InlineData("Song", "Song", null, null, null, null)]
    [InlineData("Artist - Song", "Song", "Artist", null, null, null)]
    [InlineData("Artist - Album - Song", "Song", "Artist", "Album", null, null)]
    [InlineData("Artist - Album - 04 - Song", "Song", "Artist", "Album", null, 4)]
    [InlineData("Artist - Album - 4 - Song", "Song", "Artist", "Album", null, 4)]
    [InlineData("Artist - Album - Track 04 - Song", "Song", "Artist", "Album", null, 4)]
    [InlineData("Artist - Album - 2-04 - Song", "Song", "Artist", "Album", 2, 4)]
    [InlineData("Artist - Album - 04 - Song - Live", "Song - Live", "Artist", "Album", null, 4)]
    [InlineData("Artist - Album - 04 Song", "Song", "Artist", "Album", null, 4)]
    [InlineData("Artist - 04 - Song", "Song", "Artist", null, null, 4)]
    [InlineData("Artist - 12 - Song", "Song", "Artist", null, null, 12)]
    [InlineData("04 - Song", "Song", null, null, null, 4)]
    [InlineData("04. Song", "Song", null, null, null, 4)]
    [InlineData("04 - Artist - Song", "Song", "Artist", null, null, 4)]
    [InlineData("04. Artist - Song", "Song", "Artist", null, null, 4)]
    [InlineData("04 - Artist - Album - Song", "Song", "Artist", "Album", null, 4)]
    [InlineData("1-04 Song", "Song", null, null, 1, 4)]
    [InlineData("Artist - 1987 - Album - 04 - Song", "Song", "Artist", "Album", null, 4)]
    [InlineData("Artist - 1987 - Album - Song", "Song", "Artist", "Album", null, null)]
    [InlineData("Artist – Album — Song", "Song", "Artist", "Album", null, null)]
    [InlineData("Some_Artist_-_A_Song", "A Song", "Some Artist", null, null, null)]
    [InlineData("Jay-Z - 99 Problems", "99 Problems", "Jay-Z", null, null, null)]
    [InlineData("311 - Amber", "Amber", "311", null, null, null)]
    [InlineData("Prince - 1999", "1999", "Prince", null, null, null)]
    [InlineData("Prince - 1999 - 02 - Little Red Corvette", "Little Red Corvette", "Prince", "1999", null, 2)]
    [InlineData("Adele - 21 - Someone Like You", "Someone Like You", "Adele", "21", null, null)]
    public void FileNameFormatsAreRecognized(string name, string title, string? artist, string? album, int? disc, int? number) =>
        Assert.Equal(new TrackEdits(title, artist, album, null, disc, number), FileNameTags.Parse($@"C:\Music\{name}.mp3"));

    [Fact]
    public void FillReplacesOnlyMissingDetails()
    {
        // The indexer stored "04 - Song" as the title because the file has no tags.
        var track = NewTrack("Artist - Album - 04 - Song.mp3", "04 - Song", "Artist", "My album");
        var model = new TrackProperties(track, new(new("", "", "", "", 0, 0, 0), "", null));
        Assert.True(model.CanFillFromFileName);
        model.FillFromFileName();
        Assert.Null(model.TryReadEdits(out var file, out var database));
        Assert.Equal(new TrackEdits("Song", "Artist", "Album", null, null, 4), file);
        Assert.Equal(new TrackEdits("Song", null, null, null, null, 4), database);
        Assert.False(model.CanFillFromFileName);

        var tagged = new TrackProperties(track with { Title = "Song" }, new(new("Song", "Artist", "", "", 0, 0, 0), "", null));
        Assert.False(tagged.CanFillFromFileName);
    }

    [Fact]
    public void CopyAllSkipsBlanksAndEditsAreValidated()
    {
        var model = new TrackProperties(NewTrack("a.mp3", "Database", "", "Album"),
            new(new("File", "Artist", "", "", 0, 3, 0), "", null));
        model.CopyAllToDatabase();
        Assert.Null(model.TryReadEdits(out var file, out var database));
        Assert.True(file.IsEmpty);
        Assert.Equal(new TrackEdits("File", "Artist", null, null, null, 3), database);

        var number = model.Rows.Single(row => row.Label == "Track number");
        number.FileValue = "x";
        Assert.NotNull(model.TryReadEdits(out _, out _));
        number.FileValue = "";
        Assert.Null(model.TryReadEdits(out file, out _));
        Assert.Equal(0, file.TrackNumber);
        model.Rows[0].DatabaseValue = " ";
        Assert.NotNull(model.TryReadEdits(out _, out _));
    }

    [Fact]
    public async Task FileAndDatabaseEditsSaveIndependentlyAndSurviveRescan()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var store = new CatalogStore(Path.Combine(root, "catalog.db"));
        try
        {
            var path = Path.Combine(root, "Artist - Song.mp3");
            var frame = new byte[417];
            (frame[0], frame[1], frame[2]) = (0xFF, 0xFB, 0x90);
            File.WriteAllBytes(path, Enumerable.Repeat(frame, 20).SelectMany(bytes => bytes).ToArray());
            await store.InitializeAsync(default);
            var folder = await store.AddFolderAsync(root, default);
            await ScanAsync();
            var track = Assert.Single(await store.TracksAsync(new(CatalogView.AllTracks, ""), default));
            var untagged = AudioFileDetails.Read(path);
            Assert.Null(untagged.Error);
            Assert.Equal("", untagged.Tags.Title);

            var fileEdits = new TrackEdits("File title", "File artist", null, null, 2, 4);
            var databaseEdits = new TrackEdits("Database title", null, "Database album", null, null, null);
            await AudioTagFile.WriteScriptTagsAsync(path, fileEdits, commit => Task.Run(commit), (replace, stamp, change) =>
                store.SaveScriptTrack(track, databaseEdits, false, default, stamp, change, replace), default);
            await ScanAsync();

            var saved = (await store.FindTrackAsync(track.Id, default))!;
            Assert.Equal(("Database title", "Artist", "Database album", 0),
                (saved.Title, saved.Artist, saved.Album, saved.TrackNumber));
            var tags = AudioFileDetails.Read(path).Tags;
            Assert.Equal(("File title", "File artist", "", 2, 4),
                (tags.Title, tags.Artist, tags.Album, tags.Disc, tags.Number));

            async Task ScanAsync()
            {
                await store.ScanFolderAsync(folder, _ => { }, default);
                await store.EnrichAsync(_ => { }, default);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(root, true);
        }
    }

    private static Track NewTrack(string path, string title, string artist, string album) =>
        new(1, path, 0, title, artist, album, artist, 0, 0, 0, false, false);
}
