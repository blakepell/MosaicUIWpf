/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Runtime.InteropServices;
using Microsoft.Win32;
using static Launcher.Services.NativeMethods;

namespace Launcher.Services;

/// <summary>
/// A monitor's work area in physical pixels, and the number of pixels in a device-independent unit.
/// </summary>
internal readonly record struct WorkArea(int Left, int Top, int Right, int Bottom, double Scale);

/// <summary>
/// Reads and changes the parts of Windows that the launcher cooperates with.
/// </summary>
internal static class WindowsIntegration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "MosaicLauncher";

    /// <summary>
    /// Gets or sets a value that indicates whether the launcher starts, in the tray, when the user signs in.
    /// </summary>
    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
            {
                key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" {App.TrayArgument}");
            }
            else
            {
                key.DeleteValue(RunValue, false);
            }
        }
    }

    /// <summary>
    /// Gets the work area of the monitor that has the mouse pointer.
    /// </summary>
    public static WorkArea GetCurrentWorkArea()
    {
        const uint nearest = 2;
        GetCursorPos(out var cursor);
        var monitor = MonitorFromPoint(cursor, nearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
        return new WorkArea(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom, scale);
    }

    /// <summary>
    /// Gives a window the keyboard focus even though the user is working in another program.
    /// </summary>
    public static void BringToFront(IntPtr window)
    {
        // Windows allows this only for the program that received the last input, and an empty mouse event counts.
        SendInput(1, [new Input()], Marshal.SizeOf<Input>());
        SetForegroundWindow(window);

        var foreground = GetForegroundWindow();
        if (foreground == window || foreground == IntPtr.Zero)
        {
            return;
        }

        var other = GetWindowThreadProcessId(foreground, out _);
        var current = GetCurrentThreadId();
        if (other != current && AttachThreadInput(current, other, true))
        {
            SetForegroundWindow(window);
            AttachThreadInput(current, other, false);
        }
    }

    /// <summary>
    /// Returns a value that changes when the desktop background does.
    /// </summary>
    public static (string Path, DateTime Written) GetWallpaperStamp()
    {
        const uint getDesktopWallpaper = 0x0073;
        var buffer = new char[1024];
        if (!SystemParametersInfo(getDesktopWallpaper, (uint)buffer.Length, buffer, 0))
        {
            return ("", default);
        }

        var path = new string(buffer).TrimEnd('\0');
        return (path, path.Length > 0 && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default);
    }
}
