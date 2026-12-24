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
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using static Launcher.Services.NativeMethods;

namespace Launcher.Services;

/// <summary>
/// Creates launch items from files and addresses the user adds.
/// </summary>
internal static class ShortcutReader
{
    /// <summary>
    /// Creates an item that opens a file, directory, or shortcut. A shortcut's own settings are copied, so the item
    /// keeps working after the shortcut is deleted.
    /// </summary>
    public static LaunchItem FromPath(string path)
    {
        LaunchItem? item = null;

        try
        {
            item = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".lnk" => FromShellLink(path),
                ".url" => FromInternetShortcut(path, File.ReadAllLines(path)),
                _ => null
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException)
        {
            // Windows can still open the shortcut itself.
            Trace.TraceWarning("The shortcut {0} could not be read: {1}", path, ex.Message);
        }

        return item ?? new LaunchItem { Name = GetName(path), Target = path };
    }

    /// <summary>
    /// Creates an item that opens an address, or returns <see langword="null"/> when the text is not a web address.
    /// </summary>
    public static LaunchItem? FromAddress(string? text)
    {
        return Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? new LaunchItem { Name = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host, Target = uri.AbsoluteUri }
            : null;
    }

    /// <summary>
    /// Creates an item from an address the user typed, which can leave out <c>https://</c>.
    /// </summary>
    /// <returns>The item, or <see langword="null"/> when the text is not a web address.</returns>
    public static LaunchItem? FromTypedAddress(string text)
    {
        text = text.Trim();
        if (text.Contains("://", StringComparison.Ordinal))
        {
            return FromAddress(text);
        }

        // Programs on this computer seldom have a certificate. Anything else without a dot or with an @ is not a website.
        return Uri.TryCreate("https://" + text, UriKind.Absolute, out var uri) && uri.UserInfo.Length == 0 && (uri.IsLoopback || uri.Host.Contains('.'))
            ? FromAddress((uri.IsLoopback ? "http://" : "https://") + text)
            : null;
    }

    internal static LaunchItem? FromInternetShortcut(string path, IEnumerable<string> lines)
    {
        var values = lines.Select(x => x.Split('=', 2)).Where(x => x.Length == 2)
            .GroupBy(x => x[0].Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);

        if (!values.TryGetValue("URL", out var url) || url.Length == 0)
        {
            return null;
        }

        return new LaunchItem
        {
            Name = Path.GetFileNameWithoutExtension(path),
            Target = url,
            IconLocation = values.TryGetValue("IconFile", out var icon) && icon.Length > 0
                ? $"{icon},{values.GetValueOrDefault("IconIndex", "0")}"
                : null
        };
    }

    private static LaunchItem? FromShellLink(string path)
    {
        var link = (IShellLink)new ShellLink();

        try
        {
            ((IPersistFile)link).Load(path, 0);
            var target = Read(link.GetPath);

            // Store apps have no path. Windows Installer shortcuts report a copy of their icon instead of the program.
            var installer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Installer") + @"\";
            if (target.Length == 0 || target.StartsWith(installer, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var iconPath = new StringBuilder(1024);
            link.GetIconLocation(iconPath, iconPath.Capacity, out var iconIndex);
            link.GetShowCmd(out var show);

            return new LaunchItem
            {
                Name = Path.GetFileNameWithoutExtension(path),
                Target = target,
                Arguments = Read((text, length, _, _) => link.GetArguments(text, length)),
                WorkingDirectory = Read((text, length, _, _) => link.GetWorkingDirectory(text, length)),
                WindowState = show switch
                {
                    3 => LaunchWindowState.Maximized,
                    7 => LaunchWindowState.Minimized,
                    _ => LaunchWindowState.Normal
                },
                IconLocation = iconPath.Length > 0 ? $"{iconPath},{iconIndex}" : null
            };
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    private static string Read(Action<StringBuilder, int, IntPtr, uint> read)
    {
        // Arguments can be far longer than a path.
        var text = new StringBuilder(32768);
        read(text, text.Capacity, IntPtr.Zero, 0);
        return text.ToString();
    }

    private static string GetName(string path)
    {
        if (Directory.Exists(path))
        {
            var directory = new DirectoryInfo(path).Name;
            return directory.Length > 0 ? directory : path;
        }

        if (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
            && FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 0 } description)
        {
            return description;
        }

        return Path.GetFileNameWithoutExtension(path);
    }
}
