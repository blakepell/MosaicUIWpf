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
using System.Text.Json;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace MusicVault;

/// <summary>An iTunes search match and its optional cover preview.</summary>
internal sealed partial class AlbumArtMatch(string artist, string song, string album, Uri artwork) : ObservableObject
{
    public string Artist { get; } = artist;
    public string Song { get; } = song;
    public string Album { get; } = album;
    internal Uri Artwork { get; } = artwork;

    [ObservableProperty] private BitmapSource? _preview;
}

/// <summary>Looks up cover artwork for a user-selected song and fetches its image.</summary>
internal static class AlbumArtService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15),
        MaxResponseContentBufferSize = 12 * 1024 * 1024
    };

    internal static async Task<AlbumArtMatch[]> SearchAsync(string artist, string song, CancellationToken token)
    {
        var term = Uri.EscapeDataString($"{artist} {song}".Trim());
        var json = await Http.GetByteArrayAsync($"https://itunes.apple.com/search?term={term}&entity=song&limit=25", token)
            .ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        var matches = new List<AlbumArtMatch>();
        foreach (var result in document.RootElement.GetProperty("results").EnumerateArray())
        {
            if (!Uri.TryCreate(ReadString(result, "artworkUrl100"), UriKind.Absolute, out var artwork)
                || artwork.Scheme != Uri.UriSchemeHttps
                || !artwork.Host.EndsWith(".mzstatic.com", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matches.Add(new(ReadString(result, "artistName"), ReadString(result, "trackName"),
                ReadString(result, "collectionName"), artwork));
        }

        return matches.OrderByDescending(match =>
                string.Equals(match.Artist, artist, StringComparison.OrdinalIgnoreCase)
                && string.Equals(match.Song, song, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(match => match.Artwork)
            .ToArray();
    }

    internal static async Task<BitmapSource> PreviewAsync(AlbumArtMatch match, CancellationToken token)
    {
        var image = await Http.GetByteArrayAsync(match.Artwork, token).ConfigureAwait(false);
        return await Task.Run(() => Decode(image, 100), token).ConfigureAwait(false);
    }

    internal static async Task<byte[]> DownloadAsync(AlbumArtMatch match, CancellationToken token)
    {
        var large = new Uri(match.Artwork.AbsoluteUri.Replace("/100x100", "/600x600", StringComparison.Ordinal));
        byte[] image;
        try
        {
            image = await Http.GetByteArrayAsync(large, token).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (large != match.Artwork && ex.StatusCode == HttpStatusCode.NotFound)
        {
            image = await Http.GetByteArrayAsync(match.Artwork, token).ConfigureAwait(false);
        }

        return await Task.Run(() =>
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(BitmapFrame.Create(Decode(image, 600)));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }, token).ConfigureAwait(false);
    }

    private static BitmapSource Decode(byte[] data, int size)
    {
        using var stream = new MemoryStream(data, writable: false);
        return ArtworkCache.Decode(stream, size);
    }

    private static string ReadString(JsonElement result, string key) =>
        result.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}
