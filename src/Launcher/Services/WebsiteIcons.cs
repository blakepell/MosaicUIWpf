/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace Launcher.Services;

/// <summary>
/// Downloads the icons of websites and keeps them on this computer, so each site is asked only once.
/// </summary>
/// <param name="folder">The folder to keep the icons in.</param>
/// <param name="handler">Sends the requests.</param>
internal sealed partial class WebsiteIcons(string folder, HttpMessageHandler handler)
{
    // An icon this large is sharp on the largest tile, so nothing better is looked for.
    private const int GoodSize = 96;
    private const int MaxSize = 192;
    private const int MaxSourceSize = 4096;
    private const int MaxAttempts = 8;
    private const int MaxPageBytes = 1024 * 1024;
    private const int MaxIconBytes = 4 * 1024 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _downloads = new();
    private readonly HttpClient _client = CreateClient(handler);

    /// <summary>
    /// Gets the icons that the launcher uses.
    /// </summary>
    public static WebsiteIcons Default { get; } = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), App.AppFolder, "WebsiteIcons"),
        new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(8)
        });

    /// <summary>
    /// Returns whether a target is the address of a web page.
    /// </summary>
    public static bool IsWebsite(string target) => Uri.TryCreate(target, UriKind.Absolute, out var uri) && IsWeb(uri);

    /// <summary>
    /// Gets where a website's icon is kept, whether or not it was downloaded yet.
    /// </summary>
    public string GetPath(string address)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(address));
        return Path.Combine(folder, Convert.ToHexString(hash, 0, 12) + ".png");
    }

    /// <summary>
    /// Downloads a website's icon and replaces the one that was kept before.
    /// </summary>
    /// <returns>Whether an icon was saved. When it was not, an earlier icon is kept.</returns>
    public async Task<bool> DownloadAsync(string address)
    {
        // The same address can be on several tiles, and in the panel that adds it.
        var download = _downloads.GetOrAdd(address, x => new Lazy<Task<bool>>(() => Task.Run(() => this.DownloadCoreAsync(x))));

        try
        {
            return await download.Value;
        }
        finally
        {
            _downloads.TryRemove(new KeyValuePair<string, Lazy<Task<bool>>>(address, download));
        }
    }

    /// <summary>
    /// Finds the icons that a page names, the largest first.
    /// </summary>
    internal static (IReadOnlyList<Uri> Icons, Uri? Manifest) ReadPage(string html, Uri page)
    {
        var root = page;
        var icons = new List<(Uri Address, int Size)>();
        Uri? manifest = null;

        foreach (Match tag in TagPattern().Matches(html))
        {
            var values = AttributePattern().Matches(tag.Value)
                .GroupBy(x => x.Groups["name"].Value, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => WebUtility.HtmlDecode(x.First().Groups["value"].Value).Trim(), StringComparer.OrdinalIgnoreCase);

            if (!values.TryGetValue("href", out var href) || !Uri.TryCreate(root, href, out var address) || !IsWeb(address))
            {
                continue;
            }

            if (tag.Groups["tag"].Value.Equals("base", StringComparison.OrdinalIgnoreCase))
            {
                root = address;
                continue;
            }

            var kinds = values.GetValueOrDefault("rel", "").ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var isTouchIcon = kinds.Any(x => x.StartsWith("apple-touch-icon", StringComparison.Ordinal));

            if (kinds.Contains("manifest"))
            {
                manifest ??= address;
            }
            else if ((isTouchIcon || kinds.Contains("icon")) && !IsVector(address, values.GetValueOrDefault("type")))
            {
                icons.Add((address, GetSize(values.GetValueOrDefault("sizes"), isTouchIcon ? 180 : 32)));
            }
        }

        return (icons.OrderByDescending(x => x.Size).Select(x => x.Address).Distinct().ToList(), manifest);
    }

    /// <summary>
    /// Finds the icons that a web app manifest names, the largest first.
    /// </summary>
    internal static IReadOnlyList<Uri> ReadManifest(string json, Uri manifest)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("icons", out var icons) || icons.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var found = new List<(Uri Address, int Size)>();
            foreach (var icon in icons.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object))
            {
                // Monochrome and maskable icons are shapes to draw with, not finished pictures.
                var purpose = Read(icon, "purpose");
                if ((purpose is null || purpose.Contains("any", StringComparison.OrdinalIgnoreCase))
                    && Uri.TryCreate(manifest, Read(icon, "src") ?? "", out var address) && address != manifest
                    && IsWeb(address) && !IsVector(address, Read(icon, "type")))
                {
                    found.Add((address, GetSize(Read(icon, "sizes"), 32)));
                }
            }

            return found.OrderByDescending(x => x.Size).Select(x => x.Address).Distinct().ToList();
        }
        catch (JsonException)
        {
            return [];
        }

        static string? Read(JsonElement icon, string name) =>
            icon.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static HttpClient CreateClient(HttpMessageHandler handler)
    {
        // Many sites refuse a request that does not name a program.
        var client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) MosaicLauncher/1.0");
        return client;
    }

    private async Task<bool> DownloadCoreAsync(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var page) || !IsWeb(page))
        {
            return false;
        }

        using var timeout = new CancellationTokenSource(Timeout);
        BitmapSource? best = null;

        try
        {
            IReadOnlyList<Uri> icons = [];
            Uri? manifest = null;

            if (await this.GetAsync(page, "text/html,application/xhtml+xml", MaxPageBytes, true, timeout.Token) is { } response)
            {
                // The page can be on another site than the address, and its icons are relative to that.
                page = response.Address;
                (icons, manifest) = ReadPage(Encoding.UTF8.GetString(response.Content), page);
            }

            var attempts = 0;
            var tried = new HashSet<Uri>();
            await TryAsync(icons);

            if (IsMissing() && manifest is not null
                && await this.GetAsync(manifest, "application/manifest+json,application/json", MaxPageBytes, false, timeout.Token) is { } file)
            {
                await TryAsync(ReadManifest(Encoding.UTF8.GetString(file.Content).TrimStart('\uFEFF'), file.Address));
            }

            // Sites do not have to name the icons that are in the usual places.
            if (IsMissing())
            {
                attempts = Math.Min(attempts, MaxAttempts - 2);
                await TryAsync([new Uri(page, "/apple-touch-icon.png"), new Uri(page, "/favicon.ico")]);
            }

            bool IsMissing() => best is null || best.PixelWidth < GoodSize;

            async Task TryAsync(IEnumerable<Uri> addresses)
            {
                foreach (var icon in addresses.Where(tried.Add))
                {
                    if (!IsMissing() || attempts++ >= MaxAttempts)
                    {
                        return;
                    }

                    if (await this.GetAsync(icon, "image/*", MaxIconBytes, false, timeout.Token) is { } data
                        && await ShellThread.RunAsync(() => Decode(data.Content)) is { } image
                        && (best is null || image.PixelWidth > best.PixelWidth))
                    {
                        best = image;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Use the best icon that arrived in time.
        }

        return best is not null && this.Save(address, best);
    }

    /// <summary>
    /// Downloads a file, or returns <see langword="null"/> when the site does not supply it.
    /// </summary>
    private async Task<(byte[] Content, Uri Address)?> GetAsync(Uri address, string accept, int maxBytes, bool canCut, CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.TryAddWithoutValidation("Accept", accept);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var content = new MemoryStream();
            var buffer = new byte[16 * 1024];
            int count;

            while ((count = await stream.ReadAsync(buffer, token)) > 0)
            {
                content.Write(buffer, 0, count);
                if (content.Length > maxBytes)
                {
                    // The start of a page is enough, because its icons are named there.
                    if (canCut)
                    {
                        break;
                    }

                    return null;
                }
            }

            return (content.ToArray(), response.RequestMessage?.RequestUri ?? address);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or NotSupportedException)
        {
            Trace.TraceWarning("{0} could not be downloaded: {1}", address.Host, ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Reads the largest picture in an image or icon file, or returns <see langword="null"/> when it is something else.
    /// </summary>
    private static BitmapSource? Decode(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = decoder.Frames.Where(x => x.PixelWidth <= MaxSourceSize && x.PixelHeight <= MaxSourceSize)
                .OrderByDescending(x => x.PixelWidth).ThenByDescending(x => x.Format.BitsPerPixel).FirstOrDefault();

            // Some sites use a single transparent dot to say that they have no icon.
            if (frame is null || frame.PixelWidth < 8 || frame.PixelHeight < 8)
            {
                return null;
            }

            var scale = Math.Min(1.0, (double)MaxSize / Math.Max(frame.PixelWidth, frame.PixelHeight));
            var image = new WriteableBitmap(new FormatConvertedBitmap(new TransformedBitmap(frame, new ScaleTransform(scale, scale)), PixelFormats.Bgra32, null, 0));
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or IOException or ArgumentException or InvalidOperationException
                                       or OverflowException or COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool Save(string address, BitmapSource image)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = this.GetPath(address);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));

            // A tile can read the icon at any time, so it is replaced only when it is complete.
            using (var stream = File.Create(path + ".tmp"))
            {
                encoder.Save(stream);
            }

            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("A website's icon could not be saved: {0}", ex.Message);
            return false;
        }
    }

    private static bool IsWeb(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

    /// <summary>
    /// Returns whether an icon is an SVG drawing, which WPF cannot read.
    /// </summary>
    private static bool IsVector(Uri address, string? type)
    {
        return type?.Contains("svg", StringComparison.OrdinalIgnoreCase) == true || address.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the largest size in a list such as <c>16x16 32x32</c>.
    /// </summary>
    private static int GetSize(string? sizes, int fallback)
    {
        return (sizes ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Split('x', 'X')[0], out var size) ? size : 0).DefaultIfEmpty().Max() is > 0 and var largest ? largest : fallback;
    }

    [GeneratedRegex(@"<(?<tag>link|base)\s(?:""[^""]*""|'[^']*'|[^'"">])*>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"(?<name>[\w-]+)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s""'>]+))")]
    private static partial Regex AttributePattern();
}
