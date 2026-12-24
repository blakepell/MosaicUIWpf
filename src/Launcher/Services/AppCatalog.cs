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
/// An app that Windows lists as installed.
/// </summary>
/// <param name="Item">The launch item that opens the app.</param>
/// <param name="Location">The program or file the app opens, or the directory a packaged app is installed in.</param>
/// <param name="Arguments">The arguments the app's Start menu shortcut passes.</param>
public sealed record InstalledApp(LaunchItem Item, string Location, string Arguments)
{
    public string Name => this.Item.Name;

    /// <summary>
    /// Gets the directory the app is in, or its address when it is a web page. It is <see langword="null"/> for parts of
    /// Windows that have neither.
    /// </summary>
    public string? Folder
    {
        get
        {
            if (IconService.IsAddress(this.Location) || AppCatalog.IsPackaged(this.Item.Target) || Directory.Exists(this.Location))
            {
                return this.Location.Length > 0 ? this.Location : null;
            }

            return Path.GetDirectoryName(this.Location) is { Length: > 0 } folder ? folder : null;
        }
    }
}

/// <summary>
/// Lists installed apps, including Microsoft Store apps, which have no file to browse to.
/// </summary>
internal static class AppCatalog
{
    /// <summary>
    /// Gets the installed apps in name order.
    /// </summary>
    public static Task<IReadOnlyList<InstalledApp>> GetAppsAsync() => ShellThread.RunAsync(GetApps);

    /// <summary>
    /// Returns whether an ID belongs to a packaged app, which is how the Microsoft Store delivers them.
    /// </summary>
    public static bool IsPackaged(string appId) => appId.Contains('!');

    private static IReadOnlyList<InstalledApp> GetApps()
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new NotSupportedException("The Windows shell is not available.");
        dynamic shell = Activator.CreateInstance(type)!;

        try
        {
            var apps = new List<InstalledApp>();
            foreach (dynamic app in shell.NameSpace("shell:AppsFolder").Items())
            {
                string? name = app.Name, id = app.Path;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(id))
                {
                    var location = app.ExtendedProperty(IsPackaged(id) ? "System.AppUserModel.PackageInstallPath" : "System.Link.TargetParsingPath") as string;
                    var arguments = app.ExtendedProperty("System.Link.Arguments") as string;
                    apps.Add(new InstalledApp(new LaunchItem { Kind = LaunchItemKind.App, Name = name, Target = id }, location ?? "", arguments ?? ""));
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
