/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace Launcher.Services;

/// <summary>
/// Copies the settings file to a dated file beside it.
/// </summary>
internal static class SettingsBackup
{
    /// <summary>
    /// The name of the file that holds the launcher's settings.
    /// </summary>
    public const string FileName = "AppSettings.json";

    /// <summary>
    /// Copies the settings file to <c>AppSettings-YYYY-MM-DD.json</c>. An earlier backup is never replaced: later ones
    /// on the same day end in " (2)", " (3)" and so on.
    /// </summary>
    /// <param name="folder">The folder that holds the settings file.</param>
    /// <param name="date">The date to put in the name.</param>
    /// <returns>The path of the backup.</returns>
    public static string Create(string folder, DateTime date)
    {
        var name = FormattableString.Invariant($"AppSettings-{date:yyyy-MM-dd}");
        var path = Path.Combine(folder, name + ".json");

        for (var number = 2; File.Exists(path); number++)
        {
            path = Path.Combine(folder, $"{name} ({number}).json");
        }

        File.Copy(Path.Combine(folder, FileName), path);
        return path;
    }
}
