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
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace MusicVault;

/// <summary>Loads artwork on demand for a visible track, album, or playlist.</summary>
public sealed class CoverArt : Image
{
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Track), typeof(CoverArt),
        new PropertyMetadata(null, (element, _) => ((CoverArt)element).Refresh()));

    public Track? Track
    {
        get => (Track?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    /// <summary>Identifies the playlist whose custom cover takes precedence over track artwork.</summary>
    public static readonly DependencyProperty PlaylistProperty = DependencyProperty.Register(
        nameof(Playlist), typeof(Playlist), typeof(CoverArt),
        new PropertyMetadata(null, (element, _) => ((CoverArt)element).Refresh()));

    /// <inheritdoc cref="PlaylistProperty"/>
    public Playlist? Playlist
    {
        get => (Playlist?)GetValue(PlaylistProperty);
        set => SetValue(PlaylistProperty, value);
    }

    private CancellationTokenSource? _request;
    private (string? PlaylistPath, long PlaylistStamp, string? TrackPath, long TrackStamp)? _displayed;

    public CoverArt()
    {
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) => _request?.Cancel();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                Refresh();
            }
            else
            {
                _request?.Cancel();
            }
        };
    }

    private void Refresh()
    {
        var track = Track;
        var key = (PlaylistPath: Playlist?.CoverPath, PlaylistStamp: Playlist?.CoverStamp ?? 0,
            TrackPath: track?.Path, TrackStamp: track?.Stamp ?? 0);
        if (_displayed == key)
        {
            return;
        }

        _request?.Cancel();
        _request = null;
        _displayed = null;
        Source = null;
        if (IsLoaded && IsVisible && (key.PlaylistPath is not null || track is not null))
        {
            _request = new CancellationTokenSource();
            _ = LoadAsync(key, track, _request);
        }
    }

    private async Task LoadAsync((string? PlaylistPath, long PlaylistStamp, string? TrackPath, long TrackStamp) key,
        Track? track, CancellationTokenSource request)
    {
        try
        {
            var image = key.PlaylistPath is { } path
                ? await Task.Run(() => ArtworkCache.ReadPlaylistImage(path), request.Token)
                : null;
            if (image is null && track is not null)
            {
                image = await ArtworkCache.GetAsync(track, request.Token);
            }
            if (!request.IsCancellationRequested)
            {
                _displayed = key;
                Source = image;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Music Vault artwork could not be loaded for {0}: {1}", key.PlaylistPath ?? key.TrackPath, ex.Message);
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
            }
            request.Dispose();
        }
    }
}

internal static class ArtworkCache
{
    private const int Capacity = 240;
    private const int ImageByteLimit = 12 * 1024 * 1024;
    private static readonly SemaphoreSlim Readers = new(3);
    private static readonly object Gate = new();
    private static readonly LinkedList<((string Path, long Stamp) Key, BitmapSource? Art)> Recency = new();
    private static readonly Dictionary<(string Path, long Stamp),
        LinkedListNode<((string Path, long Stamp) Key, BitmapSource? Art)>> Cache = new();

    internal static async Task<BitmapSource?> GetAsync(Track track, CancellationToken token)
    {
        var key = (track.Path, track.Stamp);
        if (TryGet(key, out var cached))
        {
            return cached;
        }
        await Readers.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (TryGet(key, out cached))
            {
                return cached;
            }
            var image = await Task.Run(() => ReadEmbeddedImage(track.Path), token).ConfigureAwait(false);
            lock (Gate)
            {
                if (!Cache.ContainsKey(key))
                {
                    Cache.Add(key, Recency.AddFirst((key, image)));
                    if (Cache.Count > Capacity)
                    {
                        Cache.Remove(Recency.Last!.Value.Key);
                        Recency.RemoveLast();
                    }
                }
            }
            return image;
        }
        finally
        {
            Readers.Release();
        }
    }

    private static bool TryGet((string Path, long Stamp) key, out BitmapSource? image)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var node))
            {
                Recency.Remove(node);
                Recency.AddFirst(node);
                image = node.Value.Art;
                return true;
            }
            image = null;
            return false;
        }
    }

    private static BitmapSource? ReadEmbeddedImage(string path)
    {
        try
        {
            using var audio = TagLib.File.Create(path, TagLib.ReadStyle.None);
            var pictures = audio.Tag.Pictures;
            var picture = pictures.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover)
                ?? pictures.FirstOrDefault();
            if (picture is not null && picture.Data.Count <= ImageByteLimit)
            {
                using var stream = new MemoryStream(picture.Data.Data, false);
                return Decode(stream);
            }
        }
        catch (Exception ex) when (IsArtworkError(ex))
        {
            // Leave the note placeholder visible when a file has no readable cover.
        }
        return null;
    }

    private static bool IsArtworkError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or TagLib.CorruptFileException or TagLib.UnsupportedFormatException or NotSupportedException
        or ArgumentException or FormatException or System.Runtime.InteropServices.COMException;

    internal static BitmapSource? ReadPlaylistImage(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return Decode(stream);
        }
        catch (Exception ex) when (IsArtworkError(ex))
        {
            return null;
        }
    }

    internal static BitmapSource Decode(Stream stream, int size = 320)
    {
        var metadata = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var landscape = metadata.PixelWidth >= metadata.PixelHeight;
        stream.Position = 0;
        var result = new BitmapImage();
        result.BeginInit();
        result.StreamSource = stream;
        result.CacheOption = BitmapCacheOption.OnLoad;
        if (landscape)
        {
            result.DecodePixelWidth = Math.Min(metadata.PixelWidth, size);
        }
        else
        {
            result.DecodePixelHeight = Math.Min(metadata.PixelHeight, size);
        }
        result.EndInit();
        result.Freeze();
        return result;
    }
}
