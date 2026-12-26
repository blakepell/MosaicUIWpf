/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using static Launcher.Services.NativeMethods;

namespace Launcher.Services;

/// <summary>
/// Specifies how to respond to a key.
/// </summary>
[Flags]
internal enum ChordResponse
{
    None = 0,

    /// <summary>
    /// The hot key is down, so no menu must open when Windows or Alt is released.
    /// </summary>
    BlockMenus = 1,

    /// <summary>
    /// The user pressed the hot key.
    /// </summary>
    Pressed = 2,

    /// <summary>
    /// The event belongs to the hot key, so other programs must not see it.
    /// </summary>
    Swallow = 4
}

/// <summary>
/// Recognizes a hot key.
/// </summary>
/// <remarks>
/// A hot key with only modifier keys counts when they are released with no other key pressed. Shortcuts that also use
/// them, such as Ctrl+Windows+D for a new desktop, are not matches. Any other hot key counts as soon as its last key
/// goes down.
/// </remarks>
internal sealed class HotKeyChord(HotKey hotKey)
{
    private readonly int _key = hotKey.Key == Key.None ? 0 : KeyInterop.VirtualKeyFromKey(hotKey.Key);
    private bool _isArmed;
    private bool _isKeyDown;

    /// <summary>
    /// Processes one key event.
    /// </summary>
    /// <param name="key">The virtual key code.</param>
    /// <param name="isDown">Whether the key went down.</param>
    /// <param name="held">The modifier keys that were down before this event.</param>
    public ChordResponse Process(int key, bool isDown, ModifierKeys held) =>
        _key == 0 ? this.ProcessModifiers(GetModifier(key), isDown, held) : this.ProcessKey(key, isDown, held);

    /// <summary>
    /// Returns the modifier a virtual key code stands for, or <see cref="ModifierKeys.None"/> for any other key.
    /// </summary>
    public static ModifierKeys GetModifier(int key) => key switch
    {
        VkControl or VkLeftControl or VkRightControl => ModifierKeys.Control,
        VkMenu or VkLeftMenu or VkRightMenu => ModifierKeys.Alt,
        VkShift or VkLeftShift or VkRightShift => ModifierKeys.Shift,
        VkLeftWindows or VkRightWindows => ModifierKeys.Windows,
        _ => ModifierKeys.None
    };

    private ChordResponse ProcessModifiers(ModifierKeys modifier, bool isDown, ModifierKeys held)
    {
        if ((modifier & hotKey.Modifiers) == ModifierKeys.None)
        {
            _isArmed &= !isDown;
            return ChordResponse.None;
        }

        if (!isDown)
        {
            var pressed = _isArmed;
            _isArmed = false;
            return pressed ? ChordResponse.Pressed : ChordResponse.None;
        }

        // Holding a key repeats its down event, which must not start over after another key was pressed.
        if (held.HasFlag(modifier) || (held | modifier) != hotKey.Modifiers)
        {
            return ChordResponse.None;
        }

        _isArmed = true;
        return ChordResponse.BlockMenus;
    }

    private ChordResponse ProcessKey(int key, bool isDown, ModifierKeys held)
    {
        if (key != _key)
        {
            return ChordResponse.None;
        }

        // The rest of a press belongs to the hot key even when the modifier keys are released first.
        var wasDown = _isKeyDown;
        if (!isDown || wasDown)
        {
            _isKeyDown = isDown;
            return wasDown ? ChordResponse.Swallow : ChordResponse.None;
        }

        if (held != hotKey.Modifiers)
        {
            return ChordResponse.None;
        }

        _isKeyDown = true;
        return ChordResponse.BlockMenus | ChordResponse.Pressed | ChordResponse.Swallow;
    }
}

/// <summary>
/// Recognizes any of several hot keys.
/// </summary>
internal sealed class HotKeySet(IEnumerable<HotKey> hotKeys)
{
    private readonly List<(HotKey HotKey, HotKeyChord Chord)> _chords = hotKeys.Distinct().Select(x => (x, new HotKeyChord(x))).ToList();

    /// <summary>
    /// Processes one key event.
    /// </summary>
    /// <param name="key">The virtual key code.</param>
    /// <param name="isDown">Whether the key went down.</param>
    /// <param name="held">The modifier keys that were down before this event.</param>
    /// <param name="pressed">The hot key that the user pressed, if any.</param>
    public ChordResponse Process(int key, bool isDown, ModifierKeys held, out HotKey? pressed)
    {
        var result = ChordResponse.None;
        pressed = null;

        // Every hot key has to see every event, even one that belongs to another hot key.
        foreach (var (hotKey, chord) in _chords)
        {
            var response = chord.Process(key, isDown, held);
            result |= response;

            if (response.HasFlag(ChordResponse.Pressed))
            {
                pressed = hotKey;
            }
        }

        return result;
    }
}

/// <summary>
/// Watches the keyboard for hot keys. <c>RegisterHotKey</c> is not enough, because it does not accept hot keys that
/// have only modifier keys, such as Ctrl and Windows.
/// </summary>
internal sealed class HotKeyListener : IDisposable
{
    private readonly HotKeySet _hotKeys;
    private readonly Action<HotKey> _pressed;
    private readonly Dispatcher _target = Dispatcher.CurrentDispatcher;
    private readonly KeyboardHook _hook;

    /// <param name="hotKeys">The hot keys to wait for.</param>
    /// <param name="pressed">Called on the current thread's dispatcher with the hot key that was pressed.</param>
    public HotKeyListener(IEnumerable<HotKey> hotKeys, Action<HotKey> pressed)
    {
        _hotKeys = new HotKeySet(hotKeys);
        _pressed = pressed;
        _hook = new KeyboardHook(this.OnKey);
    }

    /// <summary>
    /// Gets a value that indicates whether Windows lets the launcher watch the keyboard.
    /// </summary>
    public bool IsActive => _hook.IsActive;

    public void Dispose() => _hook.Dispose();

    private bool OnKey(int key, bool isDown)
    {
        var response = _hotKeys.Process(key, isDown, GetHeldModifiers(), out var pressed);

        if (response.HasFlag(ChordResponse.BlockMenus))
        {
            KeyboardHook.PressUnassignedKey();
        }

        if (pressed is not null)
        {
            _target.BeginInvoke(DispatcherPriority.Input, () => _pressed(pressed));
        }

        return response.HasFlag(ChordResponse.Swallow);
    }

    private static ModifierKeys GetHeldModifiers() =>
        (KeyboardHook.IsDown(VkControl) ? ModifierKeys.Control : ModifierKeys.None)
        | (KeyboardHook.IsDown(VkMenu) ? ModifierKeys.Alt : ModifierKeys.None)
        | (KeyboardHook.IsDown(VkShift) ? ModifierKeys.Shift : ModifierKeys.None)
        | (KeyboardHook.IsDown(VkLeftWindows) || KeyboardHook.IsDown(VkRightWindows) ? ModifierKeys.Windows : ModifierKeys.None);
}
