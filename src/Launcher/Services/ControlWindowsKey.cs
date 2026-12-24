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
using System.Runtime.InteropServices;
using static Launcher.Services.NativeMethods;

namespace Launcher.Services;

/// <summary>
/// Specifies how to respond to a key.
/// </summary>
internal enum ChordResponse
{
    None,

    /// <summary>
    /// Ctrl and Windows are both down, so the Start menu must not open when Windows is released.
    /// </summary>
    BlockStartMenu,

    /// <summary>
    /// Ctrl and Windows were pressed and released with no other key.
    /// </summary>
    Pressed
}

/// <summary>
/// Recognizes Ctrl and the Windows key pressed together on their own. Shortcuts that also use them, such as
/// Ctrl+Windows+D for a new desktop, are not matches.
/// </summary>
internal sealed class ControlWindowsChord
{
    private bool _isArmed;

    /// <summary>
    /// Processes one key event.
    /// </summary>
    /// <param name="key">The virtual key code.</param>
    /// <param name="isDown">Whether the key went down.</param>
    /// <param name="wasControlDown">Whether Ctrl was down before this event.</param>
    /// <param name="wasWindowsDown">Whether the Windows key was down before this event.</param>
    /// <param name="isOtherModifierDown">Whether Alt or Shift is down.</param>
    public ChordResponse Process(int key, bool isDown, bool wasControlDown, bool wasWindowsDown, bool isOtherModifierDown)
    {
        var isControl = key is VkControl or VkLeftControl or VkRightControl;
        var isWindows = key is VkLeftWindows or VkRightWindows;

        if (!isControl && !isWindows)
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
        var isRepeat = isControl ? wasControlDown : wasWindowsDown;
        if (isRepeat || !(isControl ? wasWindowsDown : wasControlDown) || isOtherModifierDown)
        {
            return ChordResponse.None;
        }

        _isArmed = true;
        return ChordResponse.BlockStartMenu;
    }
}

/// <summary>
/// Watches the keyboard for Ctrl and the Windows key. Windows does not offer that pair to <c>RegisterHotKey</c>.
/// </summary>
/// <remarks>
/// Every key press waits for the hook, so it has a thread of its own that never does any other work.
/// </remarks>
internal sealed class ControlWindowsKey : IDisposable
{
    private const int KeyDown = 0x100, SystemKeyDown = 0x104;
    private static readonly UIntPtr Signature = new(0x4D4C4B31);

    private readonly ControlWindowsChord _chord = new();
    private readonly Action _pressed;
    private readonly Dispatcher _target;
    private readonly HookProc _callback;
    private Dispatcher? _dispatcher;
    private IntPtr _hook;

    /// <param name="pressed">Called on the current thread's dispatcher when the keys are pressed.</param>
    public ControlWindowsKey(Action pressed)
    {
        _pressed = pressed;
        _target = Dispatcher.CurrentDispatcher;

        // The field keeps the delegate alive while Windows holds a pointer to it.
        _callback = this.OnKey;

        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            _hook = SetWindowsHookEx(WhKeyboardLowLevel, _callback, GetModuleHandle(null), 0);

            if (_hook == IntPtr.Zero)
            {
                Trace.TraceError("The keyboard hook could not be installed: {0}", Marshal.GetLastWin32Error());
            }

            ready.Set();
            Dispatcher.Run();
            UnhookWindowsHookEx(_hook);
        }) { IsBackground = true, Name = "Launcher keyboard", Priority = ThreadPriority.AboveNormal };
        thread.Start();
        ready.Wait();
    }

    /// <summary>
    /// Gets a value that indicates whether Windows accepted the keyboard hook.
    /// </summary>
    public bool IsActive => _hook != IntPtr.Zero;

    public void Dispose() => _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var data = Marshal.PtrToStructure<KeyboardHookData>(lParam);

            if (data.ExtraInfo != Signature)
            {
                // The key's state changes after the hook returns, so these are the states before this event.
                switch (_chord.Process(data.VirtualKey, wParam is KeyDown or SystemKeyDown, IsDown(VkControl),
                            IsDown(VkLeftWindows) || IsDown(VkRightWindows), IsDown(VkMenu) || IsDown(VkShift)))
                {
                    case ChordResponse.BlockStartMenu:
                        PressUnassignedKey();
                        break;
                    case ChordResponse.Pressed:
                        _target.BeginInvoke(DispatcherPriority.Input, _pressed);
                        break;
                }
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private static void PressUnassignedKey()
    {
        const uint keyboard = 1, keyUp = 2;
        var down = new Input { Type = keyboard, Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = VkUnassigned, ExtraInfo = Signature } } };
        var up = down;
        up.Data.Keyboard.Flags = keyUp;
        SendInput(2, [down, up], Marshal.SizeOf<Input>());
    }
}
