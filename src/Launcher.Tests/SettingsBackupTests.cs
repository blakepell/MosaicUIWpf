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
using Launcher.Services;
using Xunit;

namespace Launcher.Tests;

public sealed class SettingsBackupTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("LauncherBackup").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void BackupsAreDatedAndNeverReplaced()
    {
        var settings = Path.Combine(_folder, SettingsBackup.FileName);
        var date = new DateTime(2026, 3, 7);

        File.WriteAllText(settings, "first");
        var first = SettingsBackup.Create(_folder, date);
        File.WriteAllText(settings, "second");
        var second = SettingsBackup.Create(_folder, date);

        Assert.Equal(Path.Combine(_folder, "AppSettings-2026-03-07.json"), first);
        Assert.Equal(Path.Combine(_folder, "AppSettings-2026-03-07 (2).json"), second);
        Assert.Equal("first", File.ReadAllText(first));
        Assert.Equal("second", File.ReadAllText(second));
        Assert.Equal("second", File.ReadAllText(settings));
    }
}
