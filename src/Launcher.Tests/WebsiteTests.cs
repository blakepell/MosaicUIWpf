/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Launcher.Services;
using Xunit;

namespace Launcher.Tests;

public sealed class WebsiteTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "LauncherIcons" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    [Theory]
    [InlineData("github.com", "https://github.com/")]
    [InlineData(" www.example.com/a?b=1 ", "https://www.example.com/a?b=1")]
    [InlineData("http://nas/", "http://nas/")]
    [InlineData("localhost:5000", "http://localhost:5000/")]
    [InlineData("", null)]
    [InlineData("notepad", null)]
    [InlineData("two words.com", null)]
    [InlineData("me@example.com", null)]
    [InlineData(@"C:\Windows\notepad.exe", null)]
    [InlineData("ftp://example.com", null)]
    public void TypedAddressesAreCompleted(string text, string? target) => Assert.Equal(target, ShortcutReader.FromTypedAddress(text)?.Target);

    [Fact]
    public void PageIconsAreSortedAndResolved()
    {
        var (icons, manifest) = WebsiteIcons.ReadPage("""
            <base href="/static/">
            <link rel="stylesheet" href="x.css"><link rel="mask-icon" href="mask.png">
            <LINK REL="shortcut icon" HREF=small.ico>
            <link rel="icon" type="image/svg+xml" href="a.svg"><link rel=icon href="data:,">
            <link rel='icon' sizes='16x16 256x256' href='big.png?a=1&amp;b=2'>
            <link href="//cdn.example.com/touch.png" rel="apple-touch-icon"><link rel="manifest" href="app.json">
            """, new Uri("https://example.com/a/b"));

        Assert.Equal(["https://example.com/static/big.png?a=1&b=2", "https://cdn.example.com/touch.png", "https://example.com/static/small.ico"],
            icons.Select(x => x.AbsoluteUri));
        Assert.Equal("https://example.com/static/app.json", manifest?.AbsoluteUri);
    }

    [Fact]
    public async Task LargestIconIsKept()
    {
        var site = new Site
        {
            ["https://a.test/"] = Encoding.UTF8.GetBytes("<link rel=icon sizes=512x512 href=broken.png><link rel=icon href=small.png><link rel=manifest href=/app.json>"),
            ["https://a.test/broken.png"] = Encoding.UTF8.GetBytes("<html>not found</html>"),
            ["https://a.test/small.png"] = CreatePng(16),
            ["https://a.test/app.json"] = Encoding.UTF8.GetBytes("""{"icons":[{"src":"mask.png","purpose":"maskable"},{"src":"large.png","sizes":"512x512"}]}"""),
            ["https://a.test/large.png"] = CreatePng(512)
        };
        var icons = new WebsiteIcons(_folder, site);

        Assert.True(await icons.DownloadAsync("https://a.test/"));
        Assert.Equal(192, GetWidth(icons.GetPath("https://a.test/")));
        Assert.DoesNotContain("https://a.test/favicon.ico", site.Requests);
    }

    [Fact]
    public async Task UsualPlaceIsTriedWhenThePageIsRefused()
    {
        var icons = new WebsiteIcons(_folder, new Site { ["https://a.test/favicon.ico"] = CreatePng(32) });
        Assert.True(await icons.DownloadAsync("https://a.test/deep/page"));
        Assert.Equal(32, GetWidth(icons.GetPath("https://a.test/deep/page")));
    }

    [Fact]
    public async Task EarlierIconIsKeptWhenNoneIsFound()
    {
        var site = new Site { ["https://a.test/favicon.ico"] = CreatePng(32) };
        var icons = new WebsiteIcons(_folder, site);
        Assert.False(await icons.DownloadAsync("https://b.test/"));
        Assert.True(await icons.DownloadAsync("https://a.test/"));
        site.Remove("https://a.test/favicon.ico");
        Assert.False(await icons.DownloadAsync("https://a.test/"));
        Assert.Equal(32, GetWidth(icons.GetPath("https://a.test/")));
    }

    private static byte[] CreatePng(int size)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, new byte[size * size * 4], size * 4)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static int GetWidth(string path)
    {
        using var stream = File.OpenRead(path);
        return BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0].PixelWidth;
    }

    /// <summary>
    /// Answers requests from memory, so the tests need no network.
    /// </summary>
    private sealed class Site : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _files = [];

        public List<string> Requests { get; } = [];

        public byte[] this[string address]
        {
            set => _files[address] = value;
        }

        public void Remove(string address) => _files.Remove(address);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            this.Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(_files.TryGetValue(request.RequestUri.AbsoluteUri, out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content), RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
        }
    }
}
