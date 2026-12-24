/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Themes;
using Xunit;

namespace MusicVault.Tests;

public class NowPlayingTests
{
    [Fact]
    public void UpNextFollowsPlaybackOrder()
    {
        using var vault = new VaultViewModel();
        var items = Enumerable.Range(0, 4).Select(i => new QueueItem(i,
            new Track(i + 1, $"{i}.mp3", 0, $"Song {i}", "", "", "", 0, 0, 0, false, false))).ToArray();
        Assert.Empty(vault.GetUpNext(3));
        vault.Queue = new(items);
        Assert.Equal(items[..2], vault.GetUpNext(2));

        vault.CurrentQueueItem = items[2];
        Assert.Equal([items[3]], vault.GetUpNext(5));
        vault.Repeat = RepeatMode.All;
        Assert.Equal([items[3], items[0], items[1]], vault.GetUpNext(5));

        vault.Shuffle = true;
        Assert.Equal([0, 1, 3], vault.GetUpNext(5).Select(item => item.Key).Order());
    }

    [Fact]
    public void ChordSheetsHideTheQueueWithoutClosingIt()
    {
        using var vault = new VaultViewModel();
        Assert.True(vault.ShowQueue);
        vault.NavigateSheets();
        Assert.False(vault.ShowQueue);
        Assert.True(vault.IsQueueOpen);
        vault.NavigateSettingsCommand.Execute(null);
        Assert.True(vault.ShowQueue);
    }

    [Theory]
    [InlineData(0xFF, 0xFF, 0xFF)]
    [InlineData(0x00, 0x00, 0x00)]
    [InlineData(0x10, 0x10, 0xE0)]
    [InlineData(0xFF, 0xEE, 0x00)]
    public void ColorsStayReadable(byte red, byte green, byte blue)
    {
        var pixels = new byte[40 * 20 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2]) = (blue, green, red);
        }
        var cover = BitmapSource.Create(40, 20, 96, 96, PixelFormats.Bgr32, null, pixels, 160);
        cover.Freeze();
        var art = NowPlayingArt.FromCover(cover);

        var backdrop = new byte[art.Backdrop.PixelWidth * art.Backdrop.PixelHeight * 4];
        art.Backdrop.CopyPixels(backdrop, art.Backdrop.PixelWidth * 4, 0);
        var background = NowPlayingArt.RelativeLuminance(Color.FromRgb(backdrop[2], backdrop[1], backdrop[0]));
        Assert.True(1.05 / (background + 0.05) >= 4.5, "White text needs a contrast ratio of at least 4.5.");
        Assert.True((NowPlayingArt.RelativeLuminance(art.Accent) + 0.05) / (background + 0.05) >= 3,
            "The accent needs a contrast ratio of at least 3.");
    }

    [Theory]
    [InlineData(0xFF, 0xFF, 0xFF)]
    [InlineData(0x00, 0x00, 0x00)]
    [InlineData(0x10, 0x10, 0xE0)]
    [InlineData(0xFF, 0xEE, 0x00)]
    public void LightThemeColorsStayReadable(byte red, byte green, byte blue)
    {
        var pixels = Enumerable.Repeat(new[] { blue, green, red, (byte)0 }, 400).SelectMany(pixel => pixel).ToArray();
        var cover = BitmapSource.Create(20, 20, 96, 96, PixelFormats.Bgr32, null, pixels, 80);
        cover.Freeze();
        var art = NowPlayingArt.FromCover(cover);
        var backdrop = art.CreateLightBackdrop();
        var pixel = new byte[4];
        backdrop.CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        var background = NowPlayingArt.RelativeLuminance(Color.FromRgb(pixel[2], pixel[1], pixel[0]));
        var accent = NowPlayingArt.RelativeLuminance(NowPlayingArt.Deepen(art.Accent));

        Assert.True((background + 0.05) / (accent + 0.05) >= 3, "The accent needs a contrast ratio of at least 3.");
        Assert.True(1.05 / (accent + 0.05) >= 4.5, "White symbols need a contrast ratio of at least 4.5 on the accent.");
    }

    [Fact]
    public void ArtworkColorsLeavePopupSurfacesAlone()
    {
        foreach (var theme in Enum.GetValues<MosaicThemeMode>())
        {
            var palette = VaultPalette.Create(theme, Colors.Orange, _ => Brushes.Red);
            // Drop-down lists and tooltips inside the window use these, so translucent versions would be unreadable.
            Assert.False(palette.Contains(MosaicTheme.WindowBackgroundBrush));
            Assert.False(palette.Contains(MosaicTheme.ControlBackgroundBrush));
            Assert.Equal(theme != MosaicThemeMode.HighContrast, palette.Contains(MosaicTheme.AccentBrush));
            Assert.All(new[] { "ArtAccent", "StageOnAccent", "StagePrimary", "StageSecondary", "StageTertiary", "StageHalo",
                "StageThumb", "StageTrack", "VaultCard", "VaultInset", "VaultHover", "VaultSelected", "VaultLine",
                "VaultShade", "VaultBar" }, key => Assert.IsType<SolidColorBrush>(palette[key]));
        }
    }
}
