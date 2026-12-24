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
using Launcher.Models;
using Launcher.Services;
using Xunit;

namespace Launcher.Tests;

public class DuplicateFinderTests
{
    private static LaunchItem Program(string target, string arguments = "") => new() { Name = target, Target = target, Arguments = arguments };

    private static LaunchItem App(string id, string arguments = "") => new() { Kind = LaunchItemKind.App, Name = id, Target = id, Arguments = arguments };

    [Theory]
    [InlineData(@"C:\Tools\App.exe", "", true)]
    [InlineData(@"""c:\tools\x\..\app.EXE""", " ", true)]
    [InlineData(@"C:\Tools\App.exe", "/new", false)]
    [InlineData(@"C:\Other\App.exe", "", false)]
    public void ProgramsMatchOnPathAndArguments(string target, string arguments, bool expected)
    {
        var added = Program(target, arguments);
        Assert.Equal(expected, DuplicateFinder.Find([Program(@"C:\Tools\App.exe")], [added], []).Contains(added));
    }

    [Fact]
    public void ArgumentsAreCaseSensitive()
    {
        Assert.Empty(DuplicateFinder.Find([Program(@"C:\a.exe", "-v")], [Program(@"C:\a.exe", "-V")], []));
        Assert.Single(DuplicateFinder.Find([Program(@"C:\a.exe", "-v")], [Program(@"C:\a.exe", "-v")], []));
    }

    [Fact]
    public void ProgramsInWindowsMatchWithoutADirectory()
    {
        Assert.Single(DuplicateFinder.Find([Program("notepad.exe")], [Program(Path.Combine(Environment.SystemDirectory, "notepad.exe"))], []));
    }

    [Fact]
    public void InstalledAppMatchesTheProgramItOpens()
    {
        InstalledApp[] apps = [new(App("Vendor.Tool"), @"C:\Tools\App.exe", "/home")];

        Assert.Single(DuplicateFinder.Find([Program(@"C:\Tools\App.exe", "/home")], [App("Vendor.Tool")], apps));
        Assert.Empty(DuplicateFinder.Find([Program(@"C:\Tools\App.exe")], [App("Vendor.Tool")], apps));
    }

    [Fact]
    public void StoreAndLocalCopiesOfAnAppAreDifferent()
    {
        LaunchItem store = App("Store.Game_abc!App"), local = App("Local.Game_xyz!App");
        Assert.Equal([store], DuplicateFinder.Find([App("Store.Game_abc!App")], [store, local], []));
    }

    [Fact]
    public async Task FindsItemsInFoldersAndRepeatsInTheSameList()
    {
        var folder = new LaunchItem { Kind = LaunchItemKind.Folder, Items = [Program(@"C:\a.exe")] };
        LaunchItem a = Program(@"C:\a.exe"), b = Program(@"C:\b.exe"), again = Program(@"C:\b.exe");

        Assert.Equal([a, again], await DuplicateFinder.FindAsync([folder], [a, b, again]));
    }
}
