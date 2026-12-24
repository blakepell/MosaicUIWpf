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
using System.Windows.Media.Imaging;

namespace Mosaic.UI.Wpf.Themes
{
    /// <summary>
    /// The image-dependent part of the Acrylic theme: a blurred window backdrop, a quieter opaque material for
    /// popups, and the accent colors that go with them.
    /// </summary>
    /// <remarks>
    /// The backdrop is a finished bitmap, so a window paints it as one image and nothing is blurred while the
    /// application runs. It does not follow what is behind the window.
    /// </remarks>
    internal sealed class AcrylicBackdrop
    {
        private const int Side = 96;
        private const int BlurRadius = 9;
        private const int WindowWidth = 1600;
        private const int WindowHeight = 1000;
        private const int PopupWidth = 480;
        private const int PopupHeight = 300;

        /// <summary>
        /// The dark color that popups are mixed toward.
        /// </summary>
        private static readonly Color Ink = Color.FromRgb(0x18, 0x18, 0x1C);

        private static readonly object CacheLock = new();
        private static (object Key, AcrylicBackdrop Backdrop)? _cached;

        private AcrylicBackdrop(ImageBrush window, ImageBrush popup, Color surface, Color accent)
        {
            this.Window = window;
            this.Popup = popup;
            this.Surface = surface;
            this.Accent = accent;
        }

        /// <summary>
        /// Gets the brush behind window content.
        /// </summary>
        public ImageBrush Window { get; }

        /// <summary>
        /// Gets the darker, lower-contrast brush behind popups.
        /// </summary>
        public ImageBrush Popup { get; }

        /// <summary>
        /// Gets the average popup color, for places that need a single opaque color.
        /// </summary>
        public Color Surface { get; }

        /// <summary>
        /// Gets the image's most prominent hue, bright enough to read on the backdrop.
        /// </summary>
        public Color Accent { get; }

        /// <summary>
        /// Gets the backdrop for an image, or for the fallback source when there is no usable image.
        /// </summary>
        public static AcrylicBackdrop Get(ImageSource? image, AcrylicBackdropSource source)
        {
            if (image is not null && FromCache(image, () => TryReadImage(image)) is { } custom)
            {
                return custom;
            }

            if (source == AcrylicBackdropSource.DesktopWallpaper && TryGetWallpaper() is { } wallpaper
                && FromCache(wallpaper, () => TryReadFile(wallpaper.FullName)) is { } desktop)
            {
                return desktop;
            }

            var accent = SystemColors.AccentColor;
            return FromCache(accent, () => CreateGradient(accent))!;
        }

        /// <summary>
        /// Creates the resources that ThemeManager merges after Acrylic.xaml.
        /// </summary>
        public ResourceDictionary CreateResources()
        {
            // White text and check marks sit on the deep version. The bright version marks things on dark surfaces.
            var deep = Relight(this.Accent, 0.16);
            var hover = Relight(this.Accent, 0.20);
            var border = Relight(this.Accent, 0.10);
            var resources = new ResourceDictionary
            {
                [MosaicTheme.WindowBackgroundBrush] = this.Window,
                [MosaicTheme.WindowBackgroundColor] = this.Surface,
                [MosaicTheme.ControlBackgroundColor] = this.Surface,
                [MosaicTheme.AccentColor] = deep,
                [MosaicTheme.AccentHoverColor] = hover,
                [MosaicTheme.AccentBorderColor] = border,
                [MosaicTheme.SelectionBackgroundColor] = deep,
                [MosaicTheme.ControlPressedBackgroundColor] = deep,
                [MosaicTheme.ControlPressedBorderColor] = deep,
                [MosaicTheme.ControlSelectedBorderColor] = this.Accent,
                [MosaicTheme.HyperLinkColor] = this.Accent,
                [MosaicTheme.HyperLinkHoverColor] = Colors.White,
                [MosaicTheme.RibbonTabSelectedForegroundColor] = this.Accent,
                [MosaicTheme.RibbonTabIndicatorColor] = this.Accent
            };

            foreach (var key in new object[]
                     {
                         MosaicTheme.PopupBackgroundBrush, MosaicTheme.PopupControlBackgroundBrush, MosaicTheme.PopupTextBackgroundBrush,
                         MosaicTheme.RibbonPopupBackgroundBrush, MosaicTheme.RibbonBackstageContentBackgroundBrush,
                         "Menu.Popup.Background", "ToolBarSubMenuBackground"
                     })
            {
                resources[key] = this.Popup;
            }

            return resources;
        }

        /// <summary>
        /// Returns the most recent backdrop when the key matches, because a theme switch usually reuses it.
        /// </summary>
        private static AcrylicBackdrop? FromCache(object key, Func<byte[]?> read)
        {
            lock (CacheLock)
            {
                if (_cached is { } cached && KeysMatch(cached.Key, key))
                {
                    return cached.Backdrop;
                }

                if (read() is not { } pixels)
                {
                    return null;
                }

                var backdrop = Create(pixels);

                // A mutable image can change without notice, so only a frozen one identifies its pixels.
                if (key is not Freezable { IsFrozen: false })
                {
                    _cached = (key, backdrop);
                }

                return backdrop;
            }
        }

        private static bool KeysMatch(object left, object right)
        {
            return left is FileInfo a && right is FileInfo b
                ? a.FullName == b.FullName && a.LastWriteTimeUtc == b.LastWriteTimeUtc && a.Length == b.Length
                : left.Equals(right);
        }

        private static AcrylicBackdrop Create(byte[] pixels)
        {
            var accent = PickAccent(pixels);
            var blurred = BlurAndTone(pixels);

            // The vignette is strongest at the bottom, where windows usually keep status and command areas.
            var window = Render(blurred, WindowWidth, WindowHeight, (_, y) => y < 0.5
                ? Lerp(0.85, 0.90, y * 2)
                : Lerp(0.90, 0.50, (y - 0.5) * 2), 0);
            var popup = Render(blurred, PopupWidth, PopupHeight, (_, _) => 0.8, 0.62);

            double red = 0, green = 0, blue = 0;
            for (int i = 0; i < blurred.Length; i += 3)
            {
                blue += blurred[i];
                green += blurred[i + 1];
                red += blurred[i + 2];
            }

            int count = blurred.Length / 3;
            var surface = Color.FromRgb(Mix(red / count, Ink.R), Mix(green / count, Ink.G), Mix(blue / count, Ink.B));

            return new AcrylicBackdrop(window, popup, surface, accent);

            static byte Mix(double value, byte ink) => (byte)Math.Round(Lerp(value * 0.8 * 255, ink, 0.62));
        }

        /// <summary>
        /// Reads an image as a small square of BGR32 pixels, or returns <see langword="null"/> when it cannot be read.
        /// </summary>
        private static byte[]? TryReadImage(ImageSource image)
        {
            try
            {
                if (image is BitmapImage { IsDownloading: true } || !(image.Width > 0) || !(image.Height > 0))
                {
                    return null;
                }

                BitmapSource bitmap;
                if (image is BitmapSource source)
                {
                    bitmap = source;
                }
                else
                {
                    var visual = new DrawingVisual();
                    using (var context = visual.RenderOpen())
                    {
                        context.DrawImage(image, new Rect(0, 0, Side, Side));
                    }

                    var rendered = new RenderTargetBitmap(Side, Side, 96, 96, PixelFormats.Pbgra32);
                    rendered.Render(visual);
                    bitmap = rendered;
                }

                // Premultiplied color is what shows over black, so transparent areas become dark.
                var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
                var small = new TransformedBitmap(converted, new ScaleTransform((double)Side / bitmap.PixelWidth, (double)Side / bitmap.PixelHeight));
                return ToSquare(small);
            }
            catch (Exception ex) when (IsImageError(ex))
            {
                System.Diagnostics.Trace.TraceWarning("The acrylic image could not be read: {0}", ex.Message);
                return null;
            }
        }

        private static byte[]? TryReadFile(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;

                // Lets the codec downsample, so a 4K wallpaper is not decoded at full size.
                bitmap.DecodePixelWidth = Side * 4;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                return TryReadImage(bitmap);
            }
            catch (Exception ex) when (IsImageError(ex))
            {
                System.Diagnostics.Trace.TraceWarning("The desktop wallpaper could not be read: {0}", ex.Message);
                return null;
            }
        }

        private static bool IsImageError(Exception ex)
        {
            return ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
                or InvalidOperationException or ArgumentException or COMException or OverflowException;
        }

        /// <summary>
        /// Copies a scaled bitmap into a square buffer. The scaler can round a side up or down by a pixel.
        /// </summary>
        private static byte[] ToSquare(BitmapSource bitmap)
        {
            int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
            var source = new byte[width * height * 4];
            bitmap.CopyPixels(source, width * 4, 0);
            var result = new byte[Side * Side * 4];

            for (int y = 0; y < Side; y++)
            {
                for (int x = 0; x < Side; x++)
                {
                    int from = (Math.Min(y, height - 1) * width + Math.Min(x, width - 1)) * 4;
                    Array.Copy(source, from, result, (y * Side + x) * 4, 4);
                }
            }

            return result;
        }

        private static FileInfo? TryGetWallpaper()
        {
            const uint getDesktopWallpaper = 0x0073;
            var path = new char[1024];

            if (!SystemParametersInfo(getDesktopWallpaper, (uint)path.Length, path, 0))
            {
                return null;
            }

            int length = Array.IndexOf(path, '\0');
            if (length <= 0)
            {
                return null;
            }

            try
            {
                var file = new FileInfo(new string(path, 0, length));
                return file.Exists && file.Length > 0 ? file : null;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
            {
                return null;
            }
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(uint action, uint size, [Out] char[] value, uint flags);

        private static byte[] CreateGradient(Color accent)
        {
            var (hue, saturation, _) = ToHsl(accent);
            saturation = Math.Min(saturation, 0.6);
            var pixels = new byte[Side * Side * 4];

            for (int y = 0; y < Side; y++)
            {
                for (int x = 0; x < Side; x++)
                {
                    double amount = (x + y) / (2.0 * Side);
                    var color = FromHsl((hue + amount * 0.14) % 1, saturation, 0.52 - amount * 0.34);
                    int i = (y * Side + x) * 4;
                    (pixels[i], pixels[i + 1], pixels[i + 2]) = (color.B, color.G, color.R);
                }
            }

            return pixels;
        }

        /// <summary>
        /// Blurs the pixels and limits their brightness so white text stays readable over any image.
        /// </summary>
        /// <returns>Blue, green, and red values from 0 to 1 for each pixel.</returns>
        private static double[] BlurAndTone(byte[] pixels)
        {
            const int count = Side * Side;
            var channels = new double[3][];

            for (int channel = 0; channel < 3; channel++)
            {
                var values = new double[count];
                for (int i = 0; i < count; i++)
                {
                    values[i] = pixels[i * 4 + channel] / 255.0;
                }

                // Three box blurs approximate a Gaussian blur.
                for (int pass = 0; pass < 3; pass++)
                {
                    values = Blur(values, 1, Side);
                    values = Blur(values, Side, 1);
                }

                channels[channel] = values;
            }

            var result = new double[count * 3];
            for (int i = 0; i < count; i++)
            {
                double blue = channels[0][i], green = channels[1][i], red = channels[2][i];
                double luma = 0.0722 * blue + 0.7152 * green + 0.2126 * red;
                double scale = (0.07 + 0.29 * luma) / Math.Max(0.04, luma);
                result[i * 3] = Tone(blue);
                result[i * 3 + 1] = Tone(green);
                result[i * 3 + 2] = Tone(red);

                // Blurring averages colors toward gray, so restore some saturation.
                double Tone(double value) => Math.Clamp((luma + (value - luma) * 1.45) * scale, 0, 1);
            }

            return result;
        }

        private static double[] Blur(double[] source, int step, int lineStep)
        {
            var result = new double[source.Length];
            for (int line = 0; line < Side; line++)
            {
                int start = line * lineStep;
                double sum = 0;
                for (int offset = -BlurRadius; offset <= BlurRadius; offset++)
                {
                    sum += source[start + Math.Clamp(offset, 0, Side - 1) * step];
                }

                for (int i = 0; i < Side; i++)
                {
                    result[start + i * step] = sum / (2 * BlurRadius + 1);
                    sum += source[start + Math.Min(i + BlurRadius + 1, Side - 1) * step]
                        - source[start + Math.Max(i - BlurRadius, 0) * step];
                }
            }

            return result;
        }

        /// <summary>
        /// Enlarges the blurred pixels into a brush. Fine noise hides color banding and gives the material its grain.
        /// </summary>
        private static ImageBrush Render(double[] blurred, int width, int height, Func<double, double, double> brightness, double ink)
        {
            var output = new byte[width * height * 4];
            var inks = new[] { Ink.B / 255.0, Ink.G / 255.0, Ink.R / 255.0 };

            Parallel.For(0, height, y =>
            {
                double v = (double)y / (height - 1);
                double sourceY = v * (Side - 1);
                int top = Math.Min((int)sourceY, Side - 2);
                double yAmount = sourceY - top;

                for (int x = 0; x < width; x++)
                {
                    double u = (double)x / (width - 1);
                    double sourceX = u * (Side - 1);
                    int left = Math.Min((int)sourceX, Side - 2);
                    double xAmount = sourceX - left;
                    double light = brightness(u, v);
                    double grain = (Noise(x, y) - 0.5) * 5;
                    int corner = (top * Side + left) * 3;
                    int i = (y * width + x) * 4;

                    for (int channel = 0; channel < 3; channel++)
                    {
                        double upper = Lerp(blurred[corner + channel], blurred[corner + 3 + channel], xAmount);
                        double lower = Lerp(blurred[corner + Side * 3 + channel], blurred[corner + Side * 3 + 3 + channel], xAmount);
                        double value = Lerp(Lerp(upper, lower, yAmount) * light, inks[channel], ink);
                        output[i + channel] = (byte)Math.Clamp(Math.Round(value * 255 + grain), 0, 255);
                    }
                }
            });

            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, output, width * 4);
            bitmap.Freeze();
            var brush = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Returns a repeatable pseudorandom value from 0 to 1. Hashing the position avoids the visible rows that
        /// similarly seeded generators produce.
        /// </summary>
        private static double Noise(int x, int y)
        {
            uint hash = unchecked((uint)x * 374761393u + (uint)y * 668265263u);
            hash = unchecked((hash ^ (hash >> 13)) * 1274126177u);
            hash = unchecked((hash ^ (hash >> 16)) * 2246822519u);
            return (hash ^ (hash >> 15)) / (double)uint.MaxValue;
        }

        private static double Lerp(double from, double to, double amount) => from + (to - from) * amount;

        /// <summary>
        /// Finds the most prominent saturated hue, or a warm white for an image with little color.
        /// </summary>
        private static Color PickAccent(byte[] pixels)
        {
            const int hues = 24;
            var weights = new double[hues];
            var sums = new double[hues * 3];

            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                var color = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]);
                var (hue, saturation, lightness) = ToHsl(color);
                double chroma = saturation * (1 - Math.Abs(2 * lightness - 1));
                if (chroma < 0.12)
                {
                    continue;
                }

                double weight = chroma * chroma;
                int bin = Math.Min(hues - 1, (int)(hue * hues));
                weights[bin] += weight;
                sums[bin * 3] += color.R * weight;
                sums[bin * 3 + 1] += color.G * weight;
                sums[bin * 3 + 2] += color.B * weight;
            }

            int best = Array.IndexOf(weights, weights.Max());

            // Ignore a few stray colored pixels in an otherwise black and white image.
            if (weights[best] < pixels.Length / 4 * 0.0015)
            {
                return Color.FromRgb(0xEC, 0xE6, 0xDC);
            }

            var average = Color.FromRgb((byte)(sums[best * 3] / weights[best]), (byte)(sums[best * 3 + 1] / weights[best]), (byte)(sums[best * 3 + 2] / weights[best]));
            var (h, s, l) = ToHsl(average);
            s = Math.Clamp(s, 0.4, 0.88);
            l = Math.Clamp(l, 0.6, 0.8);
            var accent = FromHsl(h, s, l);

            // Blues and purples need a higher lightness than yellows to look equally bright.
            while (RelativeLuminance(accent) < 0.38 && l < 0.9)
            {
                l += 0.02;
                accent = FromHsl(h, s, l);
            }

            return accent;
        }

        /// <summary>
        /// Darkens a color until its relative luminance is at most the given limit.
        /// </summary>
        private static Color Relight(Color color, double limit)
        {
            var (hue, saturation, lightness) = ToHsl(color);
            while (RelativeLuminance(color) > limit && lightness > 0.1)
            {
                lightness -= 0.01;
                color = FromHsl(hue, saturation, lightness);
            }

            return color;
        }

        /// <summary>
        /// Returns the WCAG relative luminance of a color.
        /// </summary>
        internal static double RelativeLuminance(Color color)
        {
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

            static double Linear(byte channel)
            {
                double value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }
        }

        private static (double Hue, double Saturation, double Lightness) ToHsl(Color color)
        {
            double red = color.R / 255.0, green = color.G / 255.0, blue = color.B / 255.0;
            double max = Math.Max(red, Math.Max(green, blue));
            double min = Math.Min(red, Math.Min(green, blue));
            double range = max - min;
            double lightness = (max + min) / 2;

            if (range == 0)
            {
                return (0, 0, lightness);
            }

            double hue = max == red ? (green - blue) / range + (green < blue ? 6 : 0)
                : max == green ? (blue - red) / range + 2
                : (red - green) / range + 4;

            return (hue / 6, range / (1 - Math.Abs(2 * lightness - 1)), lightness);
        }

        private static Color FromHsl(double hue, double saturation, double lightness)
        {
            double amount = saturation * Math.Min(lightness, 1 - lightness);
            return Color.FromRgb(Channel(0), Channel(8), Channel(4));

            byte Channel(int offset)
            {
                double k = (offset + hue * 12) % 12;
                return (byte)Math.Round(255 * (lightness - amount * Math.Clamp(Math.Min(k - 3, 9 - k), -1, 1)));
            }
        }
    }
}
