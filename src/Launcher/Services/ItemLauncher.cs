/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Launcher.Services;

/// <summary>
/// The outcome of launching an item.
/// </summary>
/// <param name="IsLaunched">Whether Windows accepted the request.</param>
/// <param name="Error">What went wrong, or <see langword="null"/> when the item was launched or the user canceled.</param>
internal readonly record struct LaunchResult(bool IsLaunched, string? Error = null);

/// <summary>
/// Opens launch items.
/// </summary>
internal static class ItemLauncher
{
    private const int ErrorCancelled = 1223;

    /// <summary>
    /// Opens an item and records the launch on it when that succeeds.
    /// </summary>
    public static async Task<LaunchResult> LaunchAsync(LaunchItem item, bool asAdministrator = false)
    {
        // Lets the program come to the front, which Windows otherwise allows only for the program the user is in.
        NativeMethods.AllowSetForegroundWindow(-1);

        var elevate = asAdministrator || item.RunAsAdministrator;
        var result = item is { Kind: LaunchItemKind.App } && AppCatalog.IsPackaged(item.Target)
            ? await Start(() => Activate(item.Target, item.Arguments))
            : await Start(() => Process.Start(CreateStartInfo(item, elevate))?.Dispose());

        if (result.IsLaunched)
        {
            item.RecordLaunch(DateTimeOffset.Now);
        }

        return result;
    }

    internal static ProcessStartInfo CreateStartInfo(LaunchItem item, bool asAdministrator)
    {
        if (item.Kind == LaunchItemKind.App)
        {
            return new ProcessStartInfo(@"shell:AppsFolder\" + item.Target) { UseShellExecute = true, Arguments = item.Arguments };
        }

        var target = Environment.ExpandEnvironmentVariables(item.Target).Trim().Trim('"');
        var directory = Environment.ExpandEnvironmentVariables(item.WorkingDirectory).Trim().Trim('"');

        if (directory.Length == 0 && !IconService.IsAddress(target) && Path.IsPathRooted(target) && !Directory.Exists(target))
        {
            directory = Path.GetDirectoryName(target) ?? "";
        }

        return new ProcessStartInfo(target)
        {
            UseShellExecute = true,
            Arguments = Environment.ExpandEnvironmentVariables(item.Arguments),
            WorkingDirectory = directory,
            Verb = asAdministrator ? "runas" : "",
            WindowStyle = item.WindowState switch
            {
                LaunchWindowState.Minimized => ProcessWindowStyle.Minimized,
                LaunchWindowState.Maximized => ProcessWindowStyle.Maximized,
                _ => ProcessWindowStyle.Normal
            }
        };
    }

    private static void Activate(string appId, string arguments)
    {
        var manager = (NativeMethods.IApplicationActivationManager)new NativeMethods.ApplicationActivationManager();

        try
        {
            Marshal.ThrowExceptionForHR(manager.ActivateApplication(appId, arguments.Length == 0 ? null : arguments, 0, out _));
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }

    private static async Task<LaunchResult> Start(Action launch)
    {
        try
        {
            // The administrator prompt blocks the call until the user answers it.
            await ShellThread.RunAloneAsync(() =>
            {
                launch();
                return true;
            });
            return new LaunchResult(true);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return new LaunchResult(false);
        }
        catch (Exception ex) when (ex is Win32Exception or COMException or InvalidOperationException or IOException or ArgumentException
                                       or UnauthorizedAccessException)
        {
            return new LaunchResult(false, ex.Message);
        }
    }
}
