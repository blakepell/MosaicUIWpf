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
using Microsoft.CSharp.RuntimeBinder;

namespace Launcher.Services;

/// <summary>
/// Finds items that open the same program with the same arguments as one the launcher already has.
/// </summary>
internal static class DuplicateFinder
{
    /// <summary>
    /// Finds the items that are already in the launcher or its folders, or that appear earlier in the same list.
    /// </summary>
    public static async Task<IReadOnlyList<LaunchItem>> FindAsync(IEnumerable<LaunchItem> root, IReadOnlyList<LaunchItem> added)
    {
        var existing = root.SelectMany(x => x.IsFolder ? x.Items : (IEnumerable<LaunchItem>)[x]).ToList();
        IReadOnlyList<InstalledApp> apps = [];

        // An installed desktop app is known only by its ID, so Windows has to say which program that is.
        if (existing.Concat(added).Any(x => x.Kind == LaunchItemKind.App && !AppCatalog.IsPackaged(x.Target)))
        {
            try
            {
                apps = await AppCatalog.GetAppsAsync();
            }
            catch (Exception ex) when (ex is COMException or NotSupportedException or InvalidCastException or RuntimeBinderException)
            {
                // Two items with the same ID are still found.
                Trace.TraceWarning("Installed apps could not be listed: {0}", ex.Message);
            }
        }

        return Find(existing, added, apps);
    }

    internal static IReadOnlyList<LaunchItem> Find(IEnumerable<LaunchItem> existing, IEnumerable<LaunchItem> added, IEnumerable<InstalledApp> apps)
    {
        var installed = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps)
        {
            installed.TryAdd(app.Item.Target, app);
        }

        var known = existing.Select(x => GetKey(x, installed)).ToHashSet();
        return added.Where(x => !known.Add(GetKey(x, installed))).ToList();
    }

    private static (string Target, string Arguments) GetKey(LaunchItem item, Dictionary<string, InstalledApp> installed)
    {
        var arguments = Environment.ExpandEnvironmentVariables(item.Arguments).Trim();

        if (item.Kind != LaunchItemKind.App)
        {
            return (Normalize(item.Target), arguments);
        }

        // Packaged apps are compared by ID, which differs between a Microsoft Store copy and a local build.
        return !AppCatalog.IsPackaged(item.Target) && installed.TryGetValue(item.Target, out var app) && app.Location.Length > 0
            ? (Normalize(app.Location), $"{app.Arguments.Trim()} {arguments}".Trim())
            : ("app:" + item.Target.ToUpperInvariant(), arguments);
    }

    private static string Normalize(string target)
    {
        target = Environment.ExpandEnvironmentVariables(target).Trim().Trim('"');

        // The case of a web address can matter.
        if (IconService.IsAddress(target))
        {
            return target;
        }

        target = IconService.FindOnPath(target);
        if (Path.IsPathFullyQualified(target))
        {
            target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        }

        return target.ToUpperInvariant();
    }
}
