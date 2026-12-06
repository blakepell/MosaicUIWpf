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

namespace MusicVault;

/// <summary>
/// A song or album that can be played, pinned, or added to a playlist.
/// </summary>
public abstract record LibraryEntry(string Title, string Artist)
{
    public abstract string Subtitle { get; }

    public abstract Track Cover { get; }

    public abstract bool Pinned { get; }
    public sealed override string ToString() => $"{Title} · {Subtitle}";
}

/// <summary>
/// A catalog track, optionally presented as a numbered playlist entry.
/// </summary>
public sealed record Track(
    long Id, string Path, long Stamp, string Title, string Artist, string Album, string AlbumArtist,
    int Disc, int TrackNumber, double Duration, bool IsFavorite, bool IsPinned,
    long PlaylistEntryId = 0, int Position = 0) : LibraryEntry(Title, Artist)
{
    internal (CatalogStore Store, long Revision)? CustomArtwork { get; init; }

    /// <summary>
    /// Gets a value that indicates whether the track has embedded or catalog-stored album art.
    /// </summary>
    public bool HasAlbumArt { get; init; }

    public string DurationText => Duration > 0 ? AudioTime.Format(Duration) : "—";

    public bool HasPosition => Position > 0;

    public override string Subtitle => string.IsNullOrEmpty(Artist) ? "Unknown artist" : Artist;

    public override Track Cover => this;

    public override bool Pinned => IsPinned;
}

/// <summary>
/// An album grouped by its album title and album artist.
/// </summary>
public sealed record Album(string Title, string Artist, Track CoverTrack, int TrackCount, bool IsPinned)
    : LibraryEntry(Title, Artist)
{
    public override string Subtitle => string.IsNullOrEmpty(Artist) ? "Unknown artist" : Artist;

    public override Track Cover => CoverTrack;

    public override bool Pinned => IsPinned;
}

/// <summary>
/// Represents an artist stored in the catalog.
/// </summary>
/// <param name="Id">The artist identifier.</param>
/// <param name="Name">The artist name.</param>
internal sealed record Artist(long Id, string Name);

/// <summary>
/// Represents an album stored in the catalog.
/// </summary>
/// <param name="Id">The album identifier.</param>
/// <param name="ArtistId">The identifier of the album artist.</param>
/// <param name="Title">The album title.</param>
/// <param name="ReleaseYear">The release year, or <see langword="null" /> when unknown.</param>
internal sealed record CatalogAlbum(long Id, long ArtistId, string Title, int? ReleaseYear = null);

/// <summary>
/// A playlist and its current track count.
/// </summary>
public sealed record Playlist(long Id, string Name, string Description, int TrackCount)
{
    internal string? FilePath { get; init; }

    internal long? LastPlayed { get; init; }

    internal long PlayCount { get; init; }

    internal string? CoverPath { get; init; }

    internal long CoverStamp { get; init; }

    public override string ToString() => Name;
}

/// <summary>
/// A configured source folder for the catalog.
/// </summary>
public sealed record MusicFolder(long Id, string Path);

/// <summary>
/// Determines what happens when the current track or queue ends.
/// </summary>
public enum RepeatMode { Off, All, One }

internal enum CatalogView { Songs, Albums, Favorites, Playlist, Album, AllTracks }
internal record CatalogQuery(CatalogView View, string Search, Playlist? Playlist = null, Album? Album = null);
internal record CatalogPage(IReadOnlyList<LibraryEntry> Entries, bool HasNext);
internal record HomeLibrary(int Count, IReadOnlyList<Track> PinnedSongs, IReadOnlyList<Album> PinnedAlbums,
    IReadOnlyList<Track> Recent);
internal record TrackTags(string Title, string Artist, string Album, string AlbumArtist, int Disc, int Number,
    double Duration, bool HasEmbeddedArtwork = false);
internal record FolderScan(int Found, int Unreadable);
internal record PlaylistImport(long PlaylistId, int Imported, int Skipped);

internal static class AudioTime
{
    internal static string Format(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
    }
}

internal static class AudioFiles
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".wma", ".aif", ".aiff" };

    internal static IReadOnlyCollection<string> SupportedExtensions => Extensions;

    internal static bool Supports(string path) => Extensions.Contains(Path.GetExtension(path));

    internal static TrackTags FromFileName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var parts = name.Split(" - ", 3, StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            3 => new(TitleOrName(parts[2]), parts[0], parts[1], "", 0, 0, 0),
            2 => new(TitleOrName(parts[1]), parts[0], "", "", 0, 0, 0),
            _ => new(name, "", "", "", 0, 0, 0)
        };

        string TitleOrName(string title) => title.Length > 0 ? title : name;
    }

    internal static TrackTags ReadTags(string path)
    {
        var guessed = FromFileName(path);
        try
        {
            using var file = TagLib.File.Create(path);
            return ReadTags(file, guessed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TagLib.UnsupportedFormatException
            or TagLib.CorruptFileException or ArgumentException or FormatException)
        {
            return guessed;
        }
    }

    internal static TrackTags ReadTags(TagLib.File file, TrackTags guessed)
    {
        var tag = file.Tag;
        return new(
            Prefer(tag.Title, guessed.Title), Prefer(tag.JoinedPerformers, guessed.Artist),
            Prefer(tag.Album, guessed.Album), Prefer(tag.JoinedAlbumArtists, ""),
            (int)Math.Min(tag.Disc, int.MaxValue), (int)Math.Min(tag.Track, int.MaxValue),
            file.Properties?.Duration.TotalSeconds ?? 0,
            tag.Pictures.Any(picture => picture.Data.Count > 0));
    }

    private static string Prefer(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
