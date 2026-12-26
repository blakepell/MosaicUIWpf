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
using System.Windows.Input;
using Launcher.Common;
using Launcher.Models;
using Launcher.Services;
using Xunit;

namespace Launcher.Tests;

public class HotKeyTests
{
    private const int Control = 0xA2, Windows = 0x5B, Alt = 0xA4, Shift = 0xA0, Enter = 0x0D, Escape = 0x1B, D = 0x44;
    private const ModifierKeys None = ModifierKeys.None, Ctrl = ModifierKeys.Control, Win = ModifierKeys.Windows;
    private const ModifierKeys CtrlAlt = ModifierKeys.Control | ModifierKeys.Alt;
    private const ChordResponse Fired = ChordResponse.BlockMenus | ChordResponse.Pressed | ChordResponse.Swallow;

    [Fact]
    public void ControlThenWindowsIsAPress()
    {
        var chord = new HotKeyChord(HotKey.Default);
        Assert.Equal(ChordResponse.None, chord.Process(Control, true, None));
        Assert.Equal(ChordResponse.BlockMenus, chord.Process(Windows, true, Ctrl));
        Assert.Equal(ChordResponse.Pressed, chord.Process(Windows, false, Ctrl | Win));
        Assert.Equal(ChordResponse.None, chord.Process(Control, false, Ctrl));
    }

    [Fact]
    public void WindowsThenControlIsAPress()
    {
        var chord = new HotKeyChord(HotKey.Default);
        chord.Process(Windows, true, None);
        Assert.Equal(ChordResponse.BlockMenus, chord.Process(Control, true, Win));
        Assert.Equal(ChordResponse.Pressed, chord.Process(Control, false, Ctrl | Win));
    }

    [Fact]
    public void OtherWindowsShortcutsAreNotAPress()
    {
        var chord = new HotKeyChord(HotKey.Default);
        chord.Process(Control, true, None);
        chord.Process(Windows, true, Ctrl);
        chord.Process(D, true, Ctrl | Win);

        // The keys repeat while they are held.
        Assert.Equal(ChordResponse.None, chord.Process(Windows, true, Ctrl | Win));
        chord.Process(D, false, Ctrl | Win);
        Assert.Equal(ChordResponse.None, chord.Process(Windows, false, Ctrl | Win));
        Assert.Equal(ChordResponse.None, chord.Process(Control, false, Ctrl));
    }

    [Fact]
    public void WindowsAloneOrWithShiftIsNotAPress()
    {
        var chord = new HotKeyChord(HotKey.Default);
        Assert.Equal(ChordResponse.None, chord.Process(Windows, true, None));
        Assert.Equal(ChordResponse.None, chord.Process(Windows, false, Win));
        Assert.Equal(ChordResponse.None, chord.Process(Windows, true, Ctrl | ModifierKeys.Shift));
        Assert.Equal(ChordResponse.None, chord.Process(Windows, false, Ctrl | Win | ModifierKeys.Shift));
    }

    [Fact]
    public void ThreeModifiersAreAPress()
    {
        var chord = new HotKeyChord(new HotKey(CtrlAlt | ModifierKeys.Shift));
        chord.Process(Control, true, None);
        Assert.Equal(ChordResponse.None, chord.Process(Alt, true, Ctrl));
        Assert.Equal(ChordResponse.BlockMenus, chord.Process(Shift, true, CtrlAlt));
        Assert.Equal(ChordResponse.Pressed, chord.Process(Alt, false, CtrlAlt | ModifierKeys.Shift));
    }

    [Fact]
    public void KeyWithModifiersIsOnePressAndIsHidden()
    {
        var chord = new HotKeyChord(new HotKey(CtrlAlt, Key.Enter));
        Assert.Equal(ChordResponse.None, chord.Process(Control, true, None));
        Assert.Equal(ChordResponse.None, chord.Process(Alt, true, Ctrl));
        Assert.Equal(Fired, chord.Process(Enter, true, CtrlAlt));
        Assert.Equal(ChordResponse.Swallow, chord.Process(Enter, true, CtrlAlt));
        Assert.Equal(ChordResponse.None, chord.Process(Alt, false, CtrlAlt));
        Assert.Equal(ChordResponse.Swallow, chord.Process(Enter, true, Ctrl));
        Assert.Equal(ChordResponse.Swallow, chord.Process(Enter, false, None));

        // The key works normally without exactly those modifiers.
        Assert.Equal(ChordResponse.None, chord.Process(Enter, true, Ctrl));
        Assert.Equal(ChordResponse.None, chord.Process(Enter, false, Ctrl));
        Assert.Equal(ChordResponse.None, chord.Process(Enter, true, CtrlAlt | ModifierKeys.Shift));
        Assert.Equal(ChordResponse.None, chord.Process(Enter, false, None));
        Assert.Equal(Fired, chord.Process(Enter, true, CtrlAlt));
    }

    [Theory]
    [InlineData(CtrlAlt, Key.Enter, true)]
    [InlineData(Ctrl | Win, Key.None, true)]
    [InlineData(None, Key.F8, true)]
    [InlineData(None, Key.F13, true)]
    [InlineData(None, Key.LaunchApplication2, true)]
    [InlineData(None, Key.OemSemicolon, false)]
    [InlineData(None, Key.None, false)]
    [InlineData(Win, Key.None, false)]
    [InlineData(None, Key.A, false)]
    [InlineData(ModifierKeys.Shift, Key.A, false)]
    [InlineData(CtrlAlt | ModifierKeys.Shift, Key.A, false)]
    [InlineData(CtrlAlt | ModifierKeys.Shift | Win, Key.None, false)]
    [InlineData(Win, Key.L, false)]
    [InlineData(CtrlAlt, Key.Delete, false)]
    public void OnlyUsableKeysAreAccepted(ModifierKeys modifiers, Key key, bool expected) =>
        Assert.Equal(expected, new HotKey(modifiers, key).GetProblem() is null);

    [Theory]
    [InlineData(CtrlAlt, Key.Enter, "Ctrl + Alt + Enter")]
    [InlineData(Ctrl | Win, Key.None, "Ctrl + Windows")]
    [InlineData(Win | ModifierKeys.Shift, Key.D4, "Windows + Shift + 4")]
    [InlineData(Ctrl, Key.PageDown, "Ctrl + Page Down")]
    [InlineData(None, Key.BrowserHome, "Browser Home")]
    public void HotKeySurvivesJsonAndHasAReadableName(ModifierKeys modifiers, Key key, string name)
    {
        var settings = new AppSettings { HotKey = new HotKey(modifiers, key), ShowInTaskbar = true };
        var copy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(settings.HotKey, copy.HotKey);
        Assert.Equal(name, copy.HotKey.ToString());
        Assert.True(copy.ShowInTaskbar);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"HotKey":null}""")]
    [InlineData("""{"HotKey":"A"}""")]
    [InlineData("""{"HotKey":"Control+Nonsense"}""")]
    [InlineData("""{"HotKey":"Control+5"}""")]
    [InlineData("""{"HotKey":{"Key":[1]}}""")]
    public void UnusableSavedHotKeyIsTheDefault(string json)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json)!;
        Assert.Equal(HotKey.Default, settings.HotKey);
        Assert.False(settings.ShowInTaskbar);
    }

    [Fact]
    public void EarlierChoiceToTurnTheHotKeyOffIsKept() =>
        Assert.False(JsonSerializer.Deserialize<AppSettings>("""{"OpenWithControlWindows":false}""")!.OpenWithHotKey);

    [Fact]
    public void SeveralHotKeysAreToldApart()
    {
        const int f13 = 0x7C;
        HotKey macro = new(None, Key.F13), combined = new(Ctrl | Win, Key.D);
        var set = new HotKeySet([HotKey.Default, macro, combined]);

        Assert.Equal(Fired, set.Process(f13, true, None, out var pressed));
        Assert.Equal(macro, pressed);
        Assert.Equal(ChordResponse.Swallow, set.Process(f13, false, None, out pressed));
        Assert.Null(pressed);

        // The keys of the default hot key are also the start of another one, which must not trigger both.
        set.Process(Control, true, None, out _);
        set.Process(Windows, true, Ctrl, out _);
        set.Process(D, true, Ctrl | Win, out pressed);
        Assert.Equal(combined, pressed);
        set.Process(D, false, Ctrl | Win, out _);
        set.Process(Windows, false, Ctrl | Win, out pressed);
        Assert.Null(pressed);

        set.Process(Windows, true, Ctrl, out _);
        set.Process(Windows, false, Ctrl | Win, out pressed);
        Assert.Equal(HotKey.Default, pressed);
    }

    [Fact]
    public void MacroKeyIsSavedAndCopiedToAndFromADraft()
    {
        var item = new LaunchItem { MacroKey = new HotKey(Ctrl, Key.F13) };
        Assert.Equal(item.MacroKey, JsonSerializer.Deserialize<LaunchItem>(JsonSerializer.Serialize(item))!.MacroKey);
        Assert.Null(JsonSerializer.Deserialize<LaunchItem>(JsonSerializer.Serialize(new LaunchItem()))!.MacroKey);

        var draft = item.CreateDraft();
        Assert.Equal(item.MacroKey, draft.MacroKey);
        draft.MacroKey = null;
        item.ApplyDraft(draft);
        Assert.Null(item.MacroKey);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"MacroKey":null}""")]
    [InlineData("""{"MacroKey":"A"}""")]
    [InlineData("""{"MacroKey":{"Key":[1]}}""")]
    public void UnusableSavedMacroKeyIsNone(string json) => Assert.Null(JsonSerializer.Deserialize<LaunchItem>(json)!.MacroKey);

    [Fact]
    public void MacroKeysAreFoundInFolders()
    {
        HotKey f13 = new(None, Key.F13), f14 = new(None, Key.F14);
        var inner = new LaunchItem { MacroKey = f14 };
        LaunchItem[] root = [new() { MacroKey = f13 }, new() { Kind = LaunchItemKind.Folder, Items = [inner, new()] }];

        Assert.Same(inner, LauncherLibrary.FindByMacroKey(root, f14));
        Assert.Null(LauncherLibrary.FindByMacroKey(root, f14, inner));
        Assert.Null(LauncherLibrary.FindByMacroKey(root, HotKey.Default));
        Assert.Equal([f13, f14], LauncherLibrary.GetMacroKeys(root));
    }

    [Fact]
    public void CaptureFinishesWhenEveryKeyIsReleased()
    {
        var capture = new HotKeyCapture();
        foreach (var key in new[] { Control, Alt, Enter, Enter })
        {
            Assert.True(capture.Process(key, true, false));
        }

        Assert.True(capture.Process(Enter, false, false));
        Assert.True(capture.Process(Control, false, false));
        Assert.False(capture.IsFinished);
        Assert.True(capture.Process(Alt, false, false));
        Assert.True(capture.IsFinished);
        Assert.False(capture.HasExtraKey);
        Assert.Equal(new HotKey(CtrlAlt, Key.Enter), capture.Keys);
    }

    [Fact]
    public void CaptureIgnoresTheKeyThatStartedIt()
    {
        // Enter clicked the button and is still held. Windows must see its release, or it would stay down.
        var capture = new HotKeyCapture();
        Assert.True(capture.Process(Enter, true, true));
        Assert.False(capture.Process(Enter, false, true));
        Assert.False(capture.IsFinished);
        Assert.Equal(new HotKey(None), capture.Keys);
    }

    [Fact]
    public void CaptureIsCanceledOnlyByEscapeAlone()
    {
        var alone = new HotKeyCapture();
        alone.Process(Escape, true, false);
        Assert.True(alone.IsCanceled);

        var combined = new HotKeyCapture();
        combined.Process(Control, true, false);
        combined.Process(Escape, true, false);
        combined.Process(D, true, false);
        Assert.False(combined.IsCanceled);
        Assert.True(combined.HasExtraKey);
    }
}
