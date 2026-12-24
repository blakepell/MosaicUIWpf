/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MusicVault;

/// <summary>
/// The cover, blurred backdrop, and accent color that the Now Playing screen derives from a track.
/// </summary>
/// <param name="Cover">The full-size cover, or <see langword="null" /> when the track has no artwork.</param>
/// <param name="Backdrop">A small, heavily blurred image that is stretched behind the screen.</param>
/// <param name="Accent">A color from the cover that is bright enough to read on the backdrop.</param>
internal sealed record NowPlayingArt(BitmapSource? Cover, BitmapSource Backdrop, Color Accent)
{
    private const int CoverSize = 1400;
    private const int Side = 96;
    private const int BlurRadius = 9;

    private static Task<BitmapSource>? _record;

    /// <summary>
    /// Gets the colors to show when no track is loaded.
    /// </summary>
    internal static NowPlayingArt Idle { get; } = FromHue(0.7);

    /// <summary>
    /// Reads and analyzes a track's artwork. Call this method on a background thread.
    /// </summary>
    internal static NowPlayingArt Load(Track track) =>
        ArtworkCache.ReadTrackImage(track, CoverSize) is { } cover ? FromCover(cover) : FromText(track.Artist + track.Album);

    internal static NowPlayingArt FromCover(BitmapSource cover)
    {
        var converted = new FormatConvertedBitmap(cover, PixelFormats.Bgr32, null, 0);
        var small = new TransformedBitmap(converted,
            new ScaleTransform((double)Side / cover.PixelWidth, (double)Side / cover.PixelHeight));
        // The scaler can round a side up or down by a pixel.
        int width = small.PixelWidth, height = small.PixelHeight;
        var pixels = new byte[width * height * 4];
        small.CopyPixels(pixels, width * 4, 0);
        var accent = PickAccent(pixels);
        return new(cover, CreateBackdrop(pixels, width, height), accent);
    }

    /// <summary>
    /// Creates a color scheme for a track without artwork. The same text always produces the same colors.
    /// </summary>
    internal static NowPlayingArt FromText(string text)
    {
        var hash = 2166136261u;
        foreach (var letter in text)
        {
            hash = (hash ^ letter) * 16777619;
        }

        return FromHue(hash % 360 / 360.0);
    }

    private static NowPlayingArt FromHue(double hue)
    {
        var pixels = new byte[Side * Side * 4];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var amount = (x + y) / (2.0 * Side);
                var color = FromHsl((hue + amount * 0.18) % 1, 0.55, 0.52 - amount * 0.34);
                var i = (y * Side + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (color.B, color.G, color.R);
            }
        }
        return new(null, CreateBackdrop(pixels, Side, Side), MakeReadable(FromHsl(hue, 0.6, 0.6)));
    }

    /// <summary>
    /// Finds the most prominent saturated hue, or a warm white for artwork with little color.
    /// </summary>
    internal static Color PickAccent(ReadOnlySpan<byte> pixels)
    {
        const int hues = 24;
        Span<double> weights = stackalloc double[hues];
        Span<double> sums = stackalloc double[hues * 3];
        weights.Clear();
        sums.Clear();
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var color = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]);
            var (hue, saturation, lightness) = ToHsl(color);
            var chroma = saturation * (1 - Math.Abs(2 * lightness - 1));
            if (chroma < 0.12)
            {
                continue;
            }

            var weight = chroma * chroma;
            var bin = Math.Min(hues - 1, (int)(hue * hues));
            weights[bin] += weight;
            sums[bin * 3] += color.R * weight;
            sums[bin * 3 + 1] += color.G * weight;
            sums[bin * 3 + 2] += color.B * weight;
        }

        var best = 0;
        for (var i = 1; i < hues; i++)
        {
            if (weights[i] > weights[best])
            {
                best = i;
            }
        }
        // Ignore a few stray colored pixels in otherwise black and white artwork.
        if (weights[best] < pixels.Length / 4 * 0.0015)
        {
            return Color.FromRgb(0xEC, 0xE6, 0xDC);
        }

        return MakeReadable(Color.FromRgb((byte)(sums[best * 3] / weights[best]),
            (byte)(sums[best * 3 + 1] / weights[best]), (byte)(sums[best * 3 + 2] / weights[best])));
    }

    private static Color MakeReadable(Color color)
    {
        var (hue, saturation, lightness) = ToHsl(color);
        saturation = Math.Clamp(saturation, 0.4, 0.88);
        lightness = Math.Clamp(lightness, 0.6, 0.8);
        color = FromHsl(hue, saturation, lightness);
        // Blues and purples need a higher lightness than yellows to look equally bright.
        while (RelativeLuminance(color) < 0.38 && lightness < 0.9)
        {
            lightness += 0.02;
            color = FromHsl(hue, saturation, lightness);
        }
        return color;
    }

    /// <summary>
    /// Darkens an accent until it reads on a light backdrop and white symbols read on it.
    /// </summary>
    internal static Color Deepen(Color color)
    {
        var (hue, saturation, lightness) = ToHsl(color);
        while (RelativeLuminance(color) > 0.16 && lightness > 0.1)
        {
            lightness -= 0.02;
            color = FromHsl(hue, saturation, lightness);
        }
        return color;
    }

    /// <summary>
    /// Returns a pastel version of the backdrop that dark text reads on.
    /// </summary>
    internal BitmapSource CreateLightBackdrop()
    {
        int width = Backdrop.PixelWidth, height = Backdrop.PixelHeight;
        var pixels = new byte[width * height * 4];
        Backdrop.CopyPixels(pixels, width * 4, 0);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var (hue, saturation, lightness) = ToHsl(Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]));
            var color = FromHsl(hue, saturation * 0.75, 0.85 + 0.15 * lightness);
            (pixels[i], pixels[i + 1], pixels[i + 2]) = (color.B, color.G, color.R);
        }
        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        result.Freeze();
        return result;
    }

    internal static double RelativeLuminance(Color color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    /// <summary>
    /// Blurs the pixels and limits their brightness so white text stays readable over any cover.
    /// </summary>
    private static BitmapSource CreateBackdrop(byte[] pixels, int width, int height)
    {
        var channels = new double[3][];
        for (var channel = 0; channel < 3; channel++)
        {
            var values = new double[width * height];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = pixels[i * 4 + channel] / 255.0;
            }
            // Three box blurs approximate a Gaussian blur.
            for (var pass = 0; pass < 3; pass++)
            {
                values = Blur(values, width, height, 1, width);
                values = Blur(values, height, width, width, 1);
            }
            channels[channel] = values;
        }

        var output = new byte[pixels.Length];
        for (var i = 0; i < width * height; i++)
        {
            double blue = channels[0][i], green = channels[1][i], red = channels[2][i];
            var luma = 0.0722 * blue + 0.7152 * green + 0.2126 * red;
            var scale = (0.07 + 0.29 * luma) / Math.Max(0.04, luma);
            output[i * 4] = Tone(blue);
            output[i * 4 + 1] = Tone(green);
            output[i * 4 + 2] = Tone(red);

            // Blurring averages colors toward gray, so restore some saturation.
            byte Tone(double value) => (byte)Math.Round(255 * Math.Clamp((luma + (value - luma) * 1.45) * scale, 0, 1));
        }

        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, output, width * 4);
        result.Freeze();
        return result;
    }

    private static double[] Blur(double[] source, int length, int lines, int step, int lineStep)
    {
        var result = new double[source.Length];
        for (var line = 0; line < lines; line++)
        {
            var start = line * lineStep;
            double sum = 0;
            for (var offset = -BlurRadius; offset <= BlurRadius; offset++)
            {
                sum += source[start + Math.Clamp(offset, 0, length - 1) * step];
            }
            for (var i = 0; i < length; i++)
            {
                result[start + i * step] = sum / (2 * BlurRadius + 1);
                sum += source[start + Math.Min(i + BlurRadius + 1, length - 1) * step]
                    - source[start + Math.Max(i - BlurRadius, 0) * step];
            }
        }
        return result;
    }

    private static (double Hue, double Saturation, double Lightness) ToHsl(Color color)
    {
        double red = color.R / 255.0, green = color.G / 255.0, blue = color.B / 255.0;
        var max = Math.Max(red, Math.Max(green, blue));
        var min = Math.Min(red, Math.Min(green, blue));
        var range = max - min;
        var lightness = (max + min) / 2;
        if (range == 0)
        {
            return (0, 0, lightness);
        }

        var hue = max == red ? (green - blue) / range + (green < blue ? 6 : 0)
            : max == green ? (blue - red) / range + 2
            : (red - green) / range + 4;
        return (hue / 6, range / (1 - Math.Abs(2 * lightness - 1)), lightness);
    }

    private static Color FromHsl(double hue, double saturation, double lightness)
    {
        var amount = saturation * Math.Min(lightness, 1 - lightness);
        return Color.FromRgb(Channel(0), Channel(8), Channel(4));

        byte Channel(int offset)
        {
            var k = (offset + hue * 12) % 12;
            return (byte)Math.Round(255 * (lightness - amount * Math.Clamp(Math.Min(k - 3, 9 - k), -1, 1)));
        }
    }

    /// <summary>
    /// Returns the shared record image, which is drawn once on a background thread.
    /// </summary>
    internal static Task<BitmapSource> GetRecordAsync() => _record ??= Task.Run(() => CreateRecord());

    /// <summary>
    /// Draws a vinyl record with grooves and the light they reflect. Call this method on a background thread.
    /// </summary>
    internal static BitmapSource CreateRecord(int size = 1000)
    {
        var random = new Random(33);
        var grooves = new double[size];
        for (var i = 0; i < grooves.Length; i++)
        {
            grooves[i] = random.NextDouble();
        }

        var pixels = new byte[size * size * 4];
        var center = (size - 1) / 2.0;
        Parallel.For(0, size, y =>
        {
            for (var x = 0; x < size; x++)
            {
                double dx = x - center, dy = y - center;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var coverage = Math.Clamp(size / 2.0 - distance, 0, 1);
                if (coverage == 0)
                {
                    continue;
                }

                var radius = distance / (size / 2.0);
                var groove = grooves[(int)distance];
                // The lead-in, the gaps between songs, and the run-out near the label are smooth.
                var smooth = radius is > 0.975 or < 0.4 || Math.Abs(radius - 0.55) < 0.004
                    || Math.Abs(radius - 0.69) < 0.004 || Math.Abs(radius - 0.83) < 0.004;
                var angle = Math.Atan2(dy, dx);
                // Circular grooves reflect a light as two opposite wedges.
                var sheen = 0.30 * Math.Pow(Math.Abs(Math.Cos(angle + 0.9)), 22)
                    + 0.12 * Math.Pow(Math.Abs(Math.Cos(angle - 0.35)), 40);
                var light = smooth ? 0.045 + sheen * 0.4 : 0.05 + 0.03 * groove + sheen * (0.55 + 0.45 * groove);
                if (radius > 0.985)
                {
                    light += 0.07;
                }

                var value = 255 * light * coverage;
                var i = (y * size + x) * 4;
                pixels[i] = (byte)Math.Min(255, value * 1.06);
                pixels[i + 1] = pixels[i + 2] = (byte)value;
                pixels[i + 3] = (byte)(255 * coverage);
            }
        });
        var result = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        result.Freeze();
        return result;
    }

    /// <summary>
    /// Creates a tile of faint noise that hides color banding in the stretched backdrop.
    /// </summary>
    internal static ImageBrush CreateGrain()
    {
        const int size = 128;
        var random = new Random(7);
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            // Premultiplied white or black at up to 2.5% opacity.
            var alpha = (byte)random.Next(0, 7);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = random.Next(2) == 0 ? alpha : (byte)0;
            pixels[i + 3] = alpha;
        }
        var tile = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        var brush = new ImageBrush(tile)
        {
            TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, size, size)
        };
        brush.Freeze();
        return brush;
    }
}
