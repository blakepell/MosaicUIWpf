/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Launcher.Models;
using Launcher.Services;
using Xunit;

namespace Launcher.Tests;

public class ServiceTests
{
    private const int Control = 0xA2, Windows = 0x5B, D = 0x44;

    [Fact]
    public void ControlThenWindowsIsAPress()
    {
        var chord = new ControlWindowsChord();
        Assert.Equal(ChordResponse.None, chord.Process(Control, true, false, false, false));
        Assert.Equal(ChordResponse.BlockStartMenu, chord.Process(Windows, true, true, false, false));
        Assert.Equal(ChordResponse.Pressed, chord.Process(Windows, false, true, true, false));
        Assert.Equal(ChordResponse.None, chord.Process(Control, false, true, false, false));
    }

    [Fact]
    public void WindowsThenControlIsAPress()
    {
        var chord = new ControlWindowsChord();
        chord.Process(Windows, true, false, false, false);
        Assert.Equal(ChordResponse.BlockStartMenu, chord.Process(Control, true, false, true, false));
        Assert.Equal(ChordResponse.Pressed, chord.Process(Control, false, true, true, false));
    }

    [Fact]
    public void OtherWindowsShortcutsAreNotAPress()
    {
        var chord = new ControlWindowsChord();
        chord.Process(Control, true, false, false, false);
        chord.Process(Windows, true, true, false, false);
        chord.Process(D, true, true, true, false);

        // The keys repeat while they are held.
        Assert.Equal(ChordResponse.None, chord.Process(Windows, true, true, true, false));
        chord.Process(D, false, true, true, false);
        Assert.Equal(ChordResponse.None, chord.Process(Windows, false, true, true, false));
        Assert.Equal(ChordResponse.None, chord.Process(Control, false, true, false, false));
    }

    [Fact]
    public void WindowsAloneOrWithShiftIsNotAPress()
    {
        var chord = new ControlWindowsChord();
        Assert.Equal(ChordResponse.None, chord.Process(Windows, true, false, false, false));
        Assert.Equal(ChordResponse.None, chord.Process(Windows, false, false, true, false));
        Assert.Equal(ChordResponse.None, chord.Process(Windows, true, true, false, true));
        Assert.Equal(ChordResponse.None, chord.Process(Windows, false, true, true, true));
    }

    [Fact]
    public void KeyboardInputMatchesTheNativeSize()
    {
        // SendInput rejects every event when this is wrong.
        Assert.Equal(IntPtr.Size == 8 ? 40 : 28, Marshal.SizeOf<NativeMethods.Input>());
    }

    [Fact]
    public void InternetShortcutKeepsAddressAndIcon()
    {
        var item = ShortcutReader.FromInternetShortcut(@"C:\Desk\Some Game.url",
            ["[InternetShortcut]", "URL=steam://rungameid/42?a=b", "IconFile=C:\\g.ico", "IconIndex=3"]);

        Assert.Equal(("Some Game", "steam://rungameid/42?a=b", "C:\\g.ico,3"), (item!.Name, item.Target, item.IconLocation));
    }

    [Theory]
    [InlineData("shell32.dll,-16", "shell32.dll", -16)]
    [InlineData(@"C:\a, b\x.ico", @"C:\a, b\x.ico", 0)]
    public void IconLocationIsSplit(string location, string path, int index) => Assert.Equal((path, index), IconService.ParseLocation(location));

    [Theory]
    [InlineData("https://www.example.com/x", "example.com")]
    [InlineData("not an address", null)]
    [InlineData("file:///c:/x", null)]
    public void OnlyWebAddressesAreAccepted(string text, string? name) => Assert.Equal(name, ShortcutReader.FromAddress(text)?.Name);

    [Fact]
    public void StartInfoUsesEveryProperty()
    {
        var item = new LaunchItem
        {
            Target = @"%windir%\System32\notepad.exe", Arguments = "a.txt", WindowState = LaunchWindowState.Maximized
        };
        var info = ItemLauncher.CreateStartInfo(item, true);
        var system = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32");

        Assert.Equal(Path.Combine(system, "notepad.exe"), info.FileName, true);
        Assert.Equal(system, info.WorkingDirectory, true);
        Assert.Equal(("a.txt", "runas", ProcessWindowStyle.Maximized, true), (info.Arguments, info.Verb, info.WindowStyle, info.UseShellExecute));
    }

    [Fact]
    public async Task ShellSuppliesProgramAndAppIcons()
    {
        Assert.NotNull(await IconService.GetIconAsync(LaunchItemKind.File, "notepad.exe", null, null));
        Assert.NotNull(await IconService.GetIconAsync(LaunchItemKind.File, @"C:\Windows", null, null));

        // A custom icon that no longer exists falls back to the system's.
        Assert.NotNull(await IconService.GetIconAsync(LaunchItemKind.File, "notepad.exe", null, @"C:\missing\icon.png"));

        var apps = await AppCatalog.GetAppsAsync();
        Assert.NotEmpty(apps);
        Assert.NotNull(await IconService.GetIconAsync(apps[0].Item.Kind, apps[0].Item.Target, null, null));
        Assert.All(apps.Where(x => AppCatalog.IsPackaged(x.Item.Target)), x => Assert.True(Path.IsPathFullyQualified(x.Folder!)));
    }

    [Theory]
    [InlineData(96, false, false)]
    [InlineData(40, false, true)]
    [InlineData(70, false, false)]
    [InlineData(70, true, true)]
    public void SmallIconsInALargeSquareAreFound(int artwork, bool hasFrame, bool expected)
    {
        const int size = 96;
        var pixels = new byte[size * size * 4];
        var start = (size - artwork) / 2;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var isArtwork = x >= start && x < start + artwork && y >= start && y < start + artwork;
                var isFrame = hasFrame && (x == 0 || y == 0 || x == size - 1 || y == size - 1);
                pixels[(y * size + x) * 4 + 3] = (byte)(isArtwork ? 255 : isFrame ? 48 : 0);
            }
        }

        Assert.Equal(expected, IconService.IsPadded(BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4)));
    }
}
