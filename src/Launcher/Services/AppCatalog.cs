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

namespace Launcher.Services;

/// <summary>
/// Lists installed apps, including Microsoft Store apps, which have no file to browse to.
/// </summary>
internal static class AppCatalog
{
    /// <summary>
    /// Gets the installed apps in name order.
    /// </summary>
    public static Task<IReadOnlyList<LaunchItem>> GetAppsAsync() => ShellThread.RunAsync(GetApps);

    /// <summary>
    /// Returns whether an ID belongs to a packaged app, which is how the Microsoft Store delivers them.
    /// </summary>
    public static bool IsPackaged(string appId) => appId.Contains('!');

    private static IReadOnlyList<LaunchItem> GetApps()
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new NotSupportedException("The Windows shell is not available.");
        dynamic shell = Activator.CreateInstance(type)!;

        try
        {
            var apps = new List<LaunchItem>();
            foreach (dynamic app in shell.NameSpace("shell:AppsFolder").Items())
            {
                string? name = app.Name, id = app.Path;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(id))
                {
                    apps.Add(new LaunchItem { Kind = LaunchItemKind.App, Name = name, Target = id });
                }
            }

            return apps.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }
}
