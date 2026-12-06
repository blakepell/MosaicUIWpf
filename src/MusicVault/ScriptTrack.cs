/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.ComponentModel;

namespace MusicVault;

/// <summary>
/// A detached track with editable catalog and audio metadata.
/// </summary>
public sealed class ScriptTrack
{
    private TrackEdits _original;

    internal ScriptTrack(Track track)
    {
        Id = track.Id;
        Path = track.Path;
        Duration = track.Duration;
        HasAlbumArt = track.HasAlbumArt;
        IsFavorite = track.IsFavorite;
        IsPinned = track.IsPinned;
        Title = track.Title;
        Artist = track.Artist;
        Album = track.Album;
        AlbumArtist = track.AlbumArtist;
        Disc = track.Disc;
        TrackNumber = track.TrackNumber;
        _original = ReadEdits();
    }

    /// <summary>
    /// Gets the catalog track identifier.
    /// </summary>
    public long Id { get; }

    /// <summary>
    /// Gets the audio file path.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the duration in seconds.
    /// </summary>
    public double Duration { get; }

    /// <summary>
    /// Gets a value that indicates whether the track has album artwork.
    /// </summary>
    public bool HasAlbumArt { get; }

    /// <summary>
    /// Gets a value that indicates whether the track is a favorite.
    /// </summary>
    public bool IsFavorite { get; }

    /// <summary>
    /// Gets a value that indicates whether the track is pinned.
    /// </summary>
    public bool IsPinned { get; }

    /// <summary>
    /// Gets or sets the track title.
    /// </summary>
    [Description("The track title. Assign a value and call client.SaveTrack to persist it.")]
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the track artist.
    /// </summary>
    public string Artist { get; set; }

    /// <summary>
    /// Gets or sets the album title.
    /// </summary>
    public string Album { get; set; }

    /// <summary>
    /// Gets or sets the album artist.
    /// </summary>
    public string AlbumArtist { get; set; }

    /// <summary>
    /// Gets or sets the disc number. Zero clears it.
    /// </summary>
    public int Disc { get; set; }

    /// <summary>
    /// Gets or sets the track number. Zero clears it.
    /// </summary>
    public int TrackNumber { get; set; }

    internal TrackEdits ReadEdits()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Disc);
        ArgumentOutOfRangeException.ThrowIfNegative(TrackNumber);

        return new(Title ?? "", Artist ?? "", Album ?? "", AlbumArtist ?? "", Disc, TrackNumber);
    }

    internal TrackEdits Changes(TrackEdits submitted) => new(
        _original.Title == submitted.Title ? null : submitted.Title,
        _original.Artist == submitted.Artist ? null : submitted.Artist,
        _original.Album == submitted.Album ? null : submitted.Album,
        _original.AlbumArtist == submitted.AlbumArtist ? null : submitted.AlbumArtist,
        _original.Disc == submitted.Disc ? null : submitted.Disc,
        _original.TrackNumber == submitted.TrackNumber ? null : submitted.TrackNumber);

    internal void AcceptChanges(TrackEdits submitted) => _original = submitted;
}

/// <summary>
/// Contains the fields requested by a script. Null means that the field was left alone.
/// </summary>
internal sealed record TrackEdits(string? Title, string? Artist, string? Album, string? AlbumArtist, int? Disc, int? TrackNumber)
{
    internal bool IsEmpty => this is
        { Title: null, Artist: null, Album: null, AlbumArtist: null, Disc: null, TrackNumber: null };
}
