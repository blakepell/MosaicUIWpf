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

    [Theory]
    [InlineData("", new string[0])]
    [InlineData("test", new[] { "test" })]
    [InlineData("\"blake pell\"", new[] { "blake pell" })]
    [InlineData("  one   \"two words\" three ", new[] { "one", "two words", "three" })]
    [InlineData("a \"\" \"b c", new[] { "a", "", "b c" })]
    public void ArgumentsAreSplitAtSpacesOutsideQuotes(string text, string[] expected)
    {
        Assert.Equal(expected, ScriptArguments.Split(text));
    }

    [Theory]
    [InlineData("[%1] [%2] [%3]", "one \"two words\"", "[one] [two words] []")]
    [InlineData("%1%2", "a b", "ab")]
    [InlineData("100%% %%1", "a", "100% %1")]
    [InlineData("?q=a%20b%2F%1", "x", "?q=a%20b%2Fx")]
    [InlineData("i % 2", "x", "i % 2")]
    public void PlaceholdersAreReplaced(string script, string arguments, string expected)
    {
        Assert.Equal(expected, ScriptArguments.Apply(script, arguments));
    }

    [Theory]
    [InlineData("search(\"%1\")", true)]
    [InlineData("search(\"%0\")", true)]
    [InlineData("search(\"a%20b\", \"%%1\")", false)]
    public void ScriptSaysWhetherItUsesArguments(string script, bool expected)
    {
        Assert.Equal(expected, ScriptArguments.IsUsedBy(script));
    }

    [Theory]
    [InlineData("\"%0\"")]
    [InlineData("'%0'")]
    [InlineData("`%0`")]
    public async Task ScriptReceivesArgumentsExactlyAsTyped(string literal)
    {
        const string text = "it's C:\\new `x` ${1 + 1} $5 \"two words\" 50%";
        var host = new ScriptHost();
        var result = await host.RunAsync(CreateScript($"globals[\"value\"] = {literal};"), text);

        Assert.Null(result.Error);
        Assert.Equal(text, host.Environment.Globals["value"]);
    }

    [Fact]
    public void TypingTheNameOfAScriptAndASpaceSelectsIt()
    {
        var kb = CreateScript("", "kb");
        var add = CreateScript("", "KB Add");
        var viewer = new LaunchItem { Name = "KB Viewer", Target = "viewer.exe" };
        LaunchItem[] items = [viewer, new LaunchItem { Kind = LaunchItemKind.Folder, Items = [kb] }, add];

        Assert.Equal([kb, add, viewer], LauncherLibrary.Search(items, "kb "));
        Assert.Equal([kb], LauncherLibrary.Search(items, "KB test"));
        Assert.Equal([kb, viewer], LauncherLibrary.Search(items, "kb v"));
        Assert.Equal([add, kb], LauncherLibrary.Search(items, "kb add \"two words\""));
        Assert.Equal([viewer, kb], LauncherLibrary.Search(items, "kb viewer"));
        Assert.Equal([add, kb], LauncherLibrary.Search(items, "kb add"));
        Assert.Empty(LauncherLibrary.Search(items, "kbtest"));

        Assert.Equal("\"two words\" x", LauncherLibrary.GetArguments(kb, " kb  \"two words\" x "));
        Assert.Equal("", LauncherLibrary.GetArguments(kb, "kb "));
        Assert.Null(LauncherLibrary.GetArguments(kb, "kb"));
        Assert.Null(LauncherLibrary.GetArguments(viewer, "KB Viewer x"));
    }

    [Fact]
    public void AliasOfAScriptTakesArguments()
    {
        var search = CreateScript("", "Knowledge Base");
        search.Alias = "kb";
        var add = CreateScript("", "kb add");
        LaunchItem[] items = [search, add];

        Assert.Equal([search], LauncherLibrary.Search(items, "KB test"));
        Assert.Equal([add, search], LauncherLibrary.Search(items, "kb add test"));
        Assert.Equal("test", LauncherLibrary.GetArguments(search, "KB test"));
        Assert.Equal("test", LauncherLibrary.GetArguments(search, "knowledge base test"));
        Assert.Null(LauncherLibrary.GetArguments(search, "kb"));

        // When the alias starts with the name, the longer one is meant.
        add.Alias = "kb add new";
        Assert.Equal("test", LauncherLibrary.GetArguments(add, "kb add new test"));
    }

    [Theory]
    [InlineData("know", "Knowledge Base ")]
    [InlineData("base", "Knowledge Base ")]
    [InlineData("k", "Knowledge Base ")]
    [InlineData("KB", "kb ")]
    [InlineData("kb one two", "kb one two")]
    [InlineData("knowledge base one", "Knowledge Base one")]
    public void CompletingAScriptKeepsTheNameOrAliasThatWasTyped(string text, string expected)
    {
        var script = CreateScript("", "Knowledge Base");
        script.Alias = "kb";
        Assert.Equal(expected, LauncherLibrary.Complete(script, text));
    }

    private static LaunchItem CreateScript(string script, string name = "Test")
    {
        return new LaunchItem { Kind = LaunchItemKind.Script, Name = name, Script = script };
    }
}
