/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */


using System.Text.Json;
using Launcher.Models;
using Launcher.Services;
using Xunit;

namespace Launcher.Tests;

public class ScriptTests
{
    [Fact]
    public async Task ScriptsShareOneEnvironment()
    {
        var host = new ScriptHost();
        Assert.Same(host.Environment, host.Environment);

        var first = CreateScript("const value = 20; globals[\"shared\"] = value + 1;");
        var second = CreateScript("const value = 2; globals[\"result\"] = globals[\"shared\"] * value;");
        Assert.True((await host.RunAsync(first)).IsLaunched);
        Assert.True((await host.RunAsync(second)).IsLaunched);

        Assert.Equal(42, Convert.ToInt32(host.Environment.Globals["result"]));
        Assert.Equal(1, first.LaunchCount);
        Assert.NotNull(first.LastLaunched);
    }

    [Fact]
    public async Task FailedScriptReportsWhyAndCanRunAgain()
    {
        var host = new ScriptHost();
        var item = CreateScript("missingFunction();");

        var result = await host.RunAsync(item);
        Assert.False(result.IsLaunched);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.False(host.IsRunning(item));

        item.Script = "globals[\"fixed\"] = true;";
        Assert.True((await host.RunAsync(item)).IsLaunched);
    }

    [Fact]
    public async Task ScriptWithSyntaxErrorReportsIt()
    {
        var result = await new ScriptHost().RunAsync(CreateScript("let = = ;"));
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task StopEndsOnlyThatScript()
    {
        var host = new ScriptHost();
        var endless = CreateScript("while (true) { }");
        var other = CreateScript("ui.Pause(300); globals[\"other\"] = true;");
        var run = host.RunAsync(endless);
        var otherRun = host.RunAsync(other);
        Assert.True(host.IsRunning(endless));
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.RunAsync(endless));

        host.Stop(endless);
        var result = await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(result.IsLaunched);
        Assert.Null(result.Error);
        Assert.False(host.IsRunning(endless));
        Assert.True((await otherRun).IsLaunched);
    }

    [Fact]
    public void ScriptIsStoredInTheSettings()
    {
        var item = CreateScript("ui.Alert(\"Hello\");\n");
        var json = JsonSerializer.Serialize(item);
        var copy = JsonSerializer.Deserialize<LaunchItem>(json)!;

        Assert.Contains("\"Kind\":\"Script\"", json);
        Assert.Equal(LaunchItemKind.Script, copy.Kind);
        Assert.Equal(item.Script, copy.Script);

        // Items saved by earlier versions have no script.
        Assert.Equal("", JsonSerializer.Deserialize<LaunchItem>("{\"Kind\":\"File\",\"Target\":\"notepad.exe\"}")!.Script);
    }

    [Fact]
    public void SavingPropertiesKeepsANewerScript()
    {
        var item = CreateScript("old");
        var draft = item.CreateDraft();
        item.Script = "new";
        draft.Name = "Renamed";
        item.ApplyDraft(draft);

        Assert.Equal("new", item.Script);
        Assert.Equal("Renamed", item.Name);
        Assert.Equal(LaunchItemKind.Script, item.Kind);
    }

    private static LaunchItem CreateScript(string script)
    {
        return new LaunchItem { Kind = LaunchItemKind.Script, Name = "Test", Script = script };
    }
}
