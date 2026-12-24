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
/// Sees every key press in Windows before any program does.
/// </summary>
/// <remarks>
/// Every key press waits for the hook, so it has a thread of its own that never does any other work.
/// </remarks>
internal sealed class KeyboardHook : IDisposable
{
    private const int KeyDown = 0x100, SystemKeyDown = 0x104;
    private static readonly UIntPtr Signature = new(0x4D4C4B31);

    private readonly Func<int, bool, bool> _process;
    private readonly HookProc _callback;
    private Dispatcher? _dispatcher;
    private IntPtr _hook;

    /// <param name="process">
    /// Called on the hook's thread with the virtual key code and whether the key went down. Returns whether to hide the
    /// event from Windows and every program.
    /// </param>
    public KeyboardHook(Func<int, bool, bool> process)
    {
        _process = process;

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

    /// <summary>
    /// Returns whether a key is down. A key's state changes after the hook returns, so while an event is processed this
    /// is the state before it.
    /// </summary>
    public static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    /// <summary>
    /// Presses a key that does nothing, so releasing Windows or Alt afterward does not open a menu.
    /// </summary>
    public static void PressUnassignedKey()
    {
        const uint keyboard = 1, keyUp = 2;
        var down = new Input { Type = keyboard, Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = VkUnassigned, ExtraInfo = Signature } } };
        var up = down;
        up.Data.Keyboard.Flags = keyUp;
        SendInput(2, [down, up], Marshal.SizeOf<Input>());
    }

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var data = Marshal.PtrToStructure<KeyboardHookData>(lParam);
            if (data.ExtraInfo != Signature && _process(data.VirtualKey, wParam is KeyDown or SystemKeyDown))
            {
                return 1;
            }
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }
}
