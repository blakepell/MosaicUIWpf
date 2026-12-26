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
using System.Text.Json.Serialization;

namespace Launcher.Models;

/// <summary>
/// Up to three keys that are pressed together: any of Ctrl, Alt, Shift, and Windows, and at most one other key.
/// </summary>
/// <param name="Modifiers">The modifier keys.</param>
/// <param name="Key">The other key, or <see cref="Key.None"/> when the hot key has only modifier keys.</param>
[JsonConverter(typeof(HotKeyJsonConverter))]
public sealed record HotKey(ModifierKeys Modifiers, Key Key = Key.None)
{
    /// <summary>
    /// The most keys a hot key can have.
    /// </summary>
    public const int MaxKeys = 3;

    private static readonly (ModifierKeys Modifier, string Name)[] ModifierNames =
    [
        (ModifierKeys.Control, "Ctrl"), (ModifierKeys.Windows, "Windows"), (ModifierKeys.Alt, "Alt"), (ModifierKeys.Shift, "Shift")
    ];

    /// <summary>
    /// Gets the hot key that opens the launcher until the user chooses another: Ctrl and Windows.
    /// </summary>
    public static HotKey Default { get; } = new(ModifierKeys.Control | ModifierKeys.Windows);

    /// <summary>
    /// Returns why these keys cannot be a hot key, or <see langword="null"/> when they can.
    /// </summary>
    public string? GetProblem()
    {
        var modifierCount = ModifierNames.Count(x => this.Modifiers.HasFlag(x.Modifier));

        if (modifierCount + (this.Key == Key.None ? 0 : 1) > MaxKeys)
        {
            return $"Use no more than {MaxKeys} keys";
        }

        if (this.Key == Key.None)
        {
            return modifierCount < 2 ? "Press at least two keys together" : null;
        }

        // Without one of these the key could no longer be typed. Function keys and media keys are never typed.
        if ((this.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.None && !IsFunctionKey(this.Key) && !IsMediaKey(this.Key))
        {
            return "Include Ctrl, Alt, or Windows";
        }

        // Windows handles these before any program can.
        return this is { Modifiers: ModifierKeys.Windows, Key: Key.L } or { Modifiers: ModifierKeys.Control | ModifierKeys.Alt, Key: Key.Delete }
            ? $"Windows reserves {this}"
            : null;
    }

    /// <summary>
    /// Returns the keys as the user knows them, such as "Ctrl + Alt + Enter".
    /// </summary>
    public override string ToString()
    {
        var names = ModifierNames.Where(x => this.Modifiers.HasFlag(x.Modifier)).Select(x => x.Name);
        return string.Join(" + ", this.Key == Key.None ? names : names.Append(GetName(this.Key)));
    }

    /// <summary>
    /// Returns the text that is saved, which does not depend on the keyboard layout.
    /// </summary>
    internal string Serialize()
    {
        var names = ModifierNames.Where(x => this.Modifiers.HasFlag(x.Modifier)).Select(x => x.Modifier.ToString());
        return string.Join('+', this.Key == Key.None ? names : names.Append(this.Key.ToString()));
    }

    /// <summary>
    /// Reads saved text.
    /// </summary>
    /// <returns>The hot key, or <see langword="null"/> when the text is not a usable one.</returns>
    internal static HotKey? Parse(string? text)
    {
        var modifiers = ModifierKeys.None;
        var key = Key.None;

        foreach (var name in (text ?? "").Split('+', StringSplitOptions.TrimEntries))
        {
            // Enum.TryParse also accepts numbers, which are never saved.
            if (name.Length == 0 || !char.IsLetter(name[0]))
            {
                return null;
            }

            if (Enum.TryParse<ModifierKeys>(name, true, out var modifier))
            {
                modifiers |= modifier;
            }
            else if (key != Key.None || !Enum.TryParse(name, true, out key))
            {
                return null;
            }
        }

        var hotKey = new HotKey(modifiers, key);
        return hotKey.GetProblem() is null ? hotKey : null;
    }

    private static bool IsFunctionKey(Key key) => key is >= Key.F1 and <= Key.F24;

    /// <summary>
    /// Returns whether a key controls the browser, the volume, or media, or opens a program such as the calculator.
    /// </summary>
    private static bool IsMediaKey(Key key) => key is >= Key.BrowserBack and <= Key.LaunchApplication2;

    private static string GetName(Key key)
    {
        if (IsMediaKey(key))
        {
            // "BrowserHome" becomes "Browser Home".
            return string.Concat(key.ToString().Select((x, i) => i > 0 && !char.IsLower(x) ? $" {x}" : x.ToString()));
        }

        switch (key)
        {
            case >= Key.D0 and <= Key.D9:
                return ((char)('0' + (key - Key.D0))).ToString();
            case >= Key.NumPad0 and <= Key.NumPad9:
                return $"Num {key - Key.NumPad0}";
            case Key.Return:
                return "Enter";
            case Key.Back:
                return "Backspace";
            case Key.Prior:
                return "Page Up";
            case Key.Next:
                return "Page Down";
            case Key.Capital:
                return "Caps Lock";
            case Key.Snapshot:
                return "Print Screen";
            case Key.Apps:
                return "Menu";
        }

        // Punctuation is in different places on different keyboards, so ask Windows what the key types.
        const uint toCharacter = 2;
        var character = key.ToString().StartsWith("Oem", StringComparison.Ordinal)
            ? (char)(NativeMethods.MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), toCharacter) & 0x7FFF)
            : '\0';
        return character > ' ' ? character.ToString() : key.ToString();
    }
}

/// <summary>
/// Saves a hot key as text such as "Control+Alt+Return". Text that is not a usable hot key is read as the default.
/// </summary>
internal sealed class HotKeyJsonConverter : JsonConverter<HotKey>
{
    public override HotKey Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return HotKey.Parse(reader.GetString()) ?? HotKey.Default;
        }

        reader.Skip();
        return HotKey.Default;
    }

    public override void Write(Utf8JsonWriter writer, HotKey value, JsonSerializerOptions options) => writer.WriteStringValue(value.Serialize());
}

/// <summary>
/// Saves a hot key that is optional. Text that is not a usable hot key is read as none.
/// </summary>
internal sealed class OptionalHotKeyJsonConverter : JsonConverter<HotKey?>
{
    public override HotKey? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return HotKey.Parse(reader.GetString());
        }

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, HotKey? value, JsonSerializerOptions options) => writer.WriteStringValue(value?.Serialize());
}
