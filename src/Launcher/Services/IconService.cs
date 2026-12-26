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
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using static Launcher.Services.NativeMethods;

namespace Launcher.Services;

/// <summary>
/// Finds the icon for a launch item.
/// </summary>
internal static class IconService
{
    private const int IconSize = 96;
    private const int SmallIconSize = 48;

    private static readonly string[] IconContainers = [".ico", ".exe", ".dll", ".icl", ".cpl", ".ocx", ".mun"];

    private static readonly Lazy<ImageSource> LinkIcon = new(() => LoadAsset("link-48.png"));
    private static readonly Lazy<ImageSource> ScriptIcon = new(() => LoadAsset("javascript-48.png"));
    private static readonly Lazy<ImageSource> EditCommandIcon = new(() => LoadAsset("edit-property-48.png"));

    /// <summary>
    /// Gets the icon of the command that edits an item.
    /// </summary>
    public static ImageSource EditIcon => EditCommandIcon.Value;

    /// <summary>
    /// Returns whether an icon is the general one for addresses, which stands in until a website's own icon is known.
    /// </summary>
    public static bool IsLinkIcon(ImageSource? icon) => icon is not null && LinkIcon.IsValueCreated && ReferenceEquals(icon, LinkIcon.Value);

    /// <summary>
    /// Gets an item's icon: the user's choice, then the shortcut's own icon, then the one Windows shows.
    /// </summary>
    /// <returns>A frozen image, or <see langword="null"/> when there is no icon.</returns>
    public static async Task<ImageSource?> GetIconAsync(LaunchItemKind kind, string target, string? iconLocation, string? customIcon)
    {
        try
        {
            return await ShellThread.RunAsync(() =>
                (string.IsNullOrEmpty(customIcon) ? null : TryRead(customIcon, LoadFile))
                ?? (string.IsNullOrEmpty(iconLocation) ? null : TryRead(iconLocation, LoadFile))
                ?? (kind == LaunchItemKind.Script ? ScriptIcon.Value : null)
                ?? (kind == LaunchItemKind.Folder || target.Length == 0 ? null : TryRead(target, x => LoadShellIcon(kind, x))));
        }
        catch (TaskCanceledException)
        {
            // The application is closing.
            return null;
        }
    }

    /// <summary>
    /// Returns whether a target is an address, such as a web page, rather than a path.
    /// </summary>
    public static bool IsAddress(string target)
    {
        return Uri.TryCreate(target, UriKind.Absolute, out var uri) && !uri.IsFile && uri.Scheme.Length > 1;
    }

    /// <summary>
    /// Splits a location such as <c>shell32.dll,-16</c> into its path and icon index.
    /// </summary>
    internal static (string Path, int Index) ParseLocation(string location)
    {
        var comma = location.LastIndexOf(',');
        return comma > 0 && int.TryParse(location.AsSpan(comma + 1), out var index)
            ? (Environment.ExpandEnvironmentVariables(location[..comma].Trim('"')), index)
            : (Environment.ExpandEnvironmentVariables(location.Trim('"')), 0);
    }

    private static ImageSource LoadAsset(string name)
    {
        var image = new BitmapImage(new Uri("pack://application:,,,/Launcher;component/Assets/" + name));
        image.Freeze();
        return image;
    }

    private static ImageSource? TryRead(string source, Func<string, ImageSource?> read)
    {
        try
        {
            return read(source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or COMException
                                       or ArgumentException or InvalidOperationException or OverflowException)
        {
            Trace.TraceWarning("The icon for {0} could not be read: {1}", source, ex.Message);
            return null;
        }
    }

    private static ImageSource? LoadFile(string location)
    {
        var (path, index) = ParseLocation(location);
        if (!File.Exists(path))
        {
            return null;
        }

        if (IconContainers.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            return ExtractIcon(path, index);
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.DecodePixelWidth = IconSize * 2;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static ImageSource? ExtractIcon(string path, int index)
    {
        if (SHDefExtractIcon(path, index, 0, out var icon, IntPtr.Zero, IconSize) != 0 || icon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DestroyIcon(icon);
        }
    }

    private static ImageSource? LoadShellIcon(LaunchItemKind kind, string target)
    {
        if (kind == LaunchItemKind.App)
        {
            return LoadShellImage(@"shell:AppsFolder\" + target);
        }

        target = Environment.ExpandEnvironmentVariables(target).Trim('"');
        if (IsAddress(target))
        {
            return (WebsiteIcons.IsWebsite(target) ? TryRead(WebsiteIcons.Default.GetPath(target), LoadFile) : null) ?? LinkIcon.Value;
        }

        return LoadShellImage(FindOnPath(target));
    }

    /// <summary>
    /// Finds a program such as <c>notepad.exe</c> the way Windows does when it is typed without a directory.
    /// </summary>
    internal static string FindOnPath(string target)
    {
        if (Path.IsPathRooted(target) || target.Contains('\\') || target.Contains('/'))
        {
            return target;
        }

        return new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) }
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            .Select(directory => Path.Combine(directory, target))
            .FirstOrDefault(File.Exists) ?? target;
    }

    private static BitmapSource? LoadShellImage(string path)
    {
        SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);

        try
        {
            var image = GetImage(factory, IconSize);

            // Windows centers an icon that has no large version in an empty square, sometimes with a frame around it.
            return image is not null && IsPadded(image) ? GetImage(factory, SmallIconSize) ?? image : image;
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static BitmapSource? GetImage(IShellItemImageFactory factory, int size)
    {
        const int iconOnly = 0x4;
        if (factory.GetImage(new NativeSize { Width = size, Height = size }, iconOnly, out var handle) != 0 || handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return ReadBitmap(handle);
        }
        finally
        {
            DeleteObject(handle);
        }
    }

    /// <summary>
    /// Copies a bitmap with its transparency, which <see cref="Imaging"/> discards.
    /// </summary>
    private static BitmapSource? ReadBitmap(IntPtr handle)
    {
        if (GetObject(handle, Marshal.SizeOf<Bitmap>(), out var bitmap) == 0 || bitmap.Width <= 0 || bitmap.Height == 0)
        {
            return null;
        }

        int width = bitmap.Width, height = Math.Abs(bitmap.Height);
        var pixels = new byte[width * height * 4];

        // A negative height asks for the top row first.
        var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var context = GetDC(IntPtr.Zero);

        try
        {
            if (GetDIBits(context, handle, 0, (uint)height, pixels, ref info, 0) == 0)
            {
                return null;
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, context);
        }

        var hasAlpha = false;
        for (int i = 3; i < pixels.Length && !hasAlpha; i += 4)
        {
            hasAlpha = pixels[i] != 0;
        }

        var image = BitmapSource.Create(width, height, 96, 96, hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    /// <summary>
    /// Returns whether an image is a small icon with empty space, and sometimes a thin frame, around it.
    /// </summary>
    internal static bool IsPadded(BitmapSource image)
    {
        const int frame = 3;
        int width = image.PixelWidth, height = image.PixelHeight;
        if (image.Format != PixelFormats.Pbgra32)
        {
            return false;
        }

        var pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        int left = width, top = height, right = -1, bottom = -1;

        for (int y = frame; y < height - frame; y++)
        {
            for (int x = frame; x < width - frame; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] > 8)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        if (right < 0)
        {
            return false;
        }

        // With a frame, the artwork inside it can fill more of the image and still be the small icon.
        var middle = height / 2 * width;
        var hasFrame = pixels[middle * 4 + 3] > 0 && pixels[(middle + width - 1) * 4 + 3] > 0
                       && pixels[width / 2 * 4 + 3] > 0 && pixels[((height - 1) * width + width / 2) * 4 + 3] > 0;
        return Math.Max((right - left + 1.0) / width, (bottom - top + 1.0) / height) < (hasFrame ? 0.9 : 0.55);
    }
}
