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
using Microsoft.Data.Sqlite;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Themes;
using Xunit;

namespace MusicVault.Tests;

public class HistoryTests
{
    private static readonly Track Song = new(1, "song.mp3", 0, "Song", "", "", "", 0, 0, 0, false, false);

    [Fact]
    public async Task BackRetracesEveryPageIncludingRepeats()
    {
        using var vault = new VaultViewModel();
        Assert.False(vault.CanGoBack);
        await vault.GoBackAsync();
        Assert.Equal(VaultScreen.Home, vault.Screen);

        vault.NavigateHomeCommand.Execute(null);
        Assert.False(vault.CanGoBack);
        vault.NavigateSettingsCommand.Execute(null);
        vault.NavigateSettingsCommand.Execute(null);
        vault.NavigateDatabaseCommand.Execute(null);
        vault.NavigateSettingsCommand.Execute(null);
        vault.NavigateSheets();
        vault.NavigateScriptingCommand.Execute(null);

        foreach (var screen in new[] { VaultScreen.Sheets, VaultScreen.Settings, VaultScreen.Database, VaultScreen.Settings, VaultScreen.Home })
        {
            Assert.True(vault.CanGoBack);
            await vault.GoBackAsync();
            Assert.Equal(screen, vault.Screen);
        }
        Assert.False(vault.CanGoBack);
    }

    [Fact]
    public async Task BackRestoresCatalogPagesAndSkipsDeletedPlaylists()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var vault = new VaultViewModel();
        try
        {
            await vault.InitializeAsync(new AppSettings(), root);
            Assert.True(vault.IsReady, vault.Status);
            var kept = (await vault.CreatePlaylistAsync("Kept", ""))!;
            var deleted = (await vault.CreatePlaylistAsync("Deleted", ""))!;
            await vault.OpenPlaylistCommand.ExecuteAsync(kept);
            vault.ShowCatalogCommand.Execute("Albums");
            vault.Search = "blue";
            vault.ShowCatalogCommand.Execute("Favorites");
            var album = new Album("Title", "Artist", Song, 1, false);
            await vault.OpenAlbumCommand.ExecuteAsync(album);
            vault.NavigateSettingsCommand.Execute(null);
            await vault.DeletePlaylistAsync(deleted);

            await vault.GoBackAsync();
            Assert.Equal(album, vault.ActiveAlbum);
            await vault.GoBackAsync();
            Assert.Equal("Favorites", vault.PageTitle);
            Assert.Equal("", vault.Search);
            await vault.GoBackAsync();
            Assert.True(vault.IsAlbumCatalog);
            Assert.Equal("blue", vault.Search);
            await vault.GoBackAsync();
            Assert.Equal(kept.Id, vault.ActivePlaylist?.Id);
            Assert.Equal("", vault.Search);
            // The deleted playlist sat between two visits to the kept one, which are now a single step.
            await vault.GoBackAsync();
            Assert.True(vault.IsHome);
            Assert.False(vault.CanGoBack);
        }
        finally
        {
            vault.Dispose();
            await DeleteCatalogAsync(root);
        }
    }

    /// <summary>
    /// Deletes the catalog once the page refreshes that navigation starts in the background have closed it.
    /// </summary>
    private static async Task DeleteCatalogAsync(string root)
    {
        for (var attempt = 0; ; attempt++)
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(root, true);
                return;
            }
            catch (IOException) when (attempt < 40)
            {
                await Task.Delay(50);
            }
        }
    }

    [Theory]
    [InlineData(MosaicThemeMode.Light, MosaicThemeMode.Light)]
    [InlineData(MosaicThemeMode.Dark, MosaicThemeMode.Dark)]
    [InlineData(MosaicThemeMode.Black, MosaicThemeMode.Dark)]
    [InlineData(MosaicThemeMode.HighContrast, MosaicThemeMode.Dark)]
    public void SavedThemesBecomeLightOrDark(MosaicThemeMode saved, MosaicThemeMode expected)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>($"{{\"PreferredTheme\":{(int)saved}}}")!;
        Assert.Equal(expected, settings.Theme);
    }
}
