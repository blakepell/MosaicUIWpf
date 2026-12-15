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
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace MusicVault;

/// <summary>
/// The tags stored in an audio file, without file name fallbacks, and the reason they can't be edited, if any.
/// </summary>
internal sealed record AudioFileDetails(TrackTags Tags, string Summary, string? Error)
{
    internal static AudioFileDetails Read(string path)
    {
        var tags = new TrackTags("", "", "", "", 0, 0, 0);
        try
        {
            using var file = TagLib.File.Create(path);
            tags = AudioFiles.ReadTags(file, tags);
            var info = new FileInfo(path);
            var summary = new List<string> { info.Extension.TrimStart('.').ToUpperInvariant() };
            if (tags.Duration > 0)
            {
                summary.Add(AudioTime.Format(tags.Duration));
            }
            if (file.Properties is { AudioBitrate: > 0 } bitrate)
            {
                summary.Add($"{bitrate.AudioBitrate:N0} kbps");
            }
            if (file.Properties is { AudioSampleRate: > 0 } sampleRate)
            {
                summary.Add($"{sampleRate.AudioSampleRate / 1000d:0.#} kHz");
            }
            summary.Add($"{info.Length / 1048576d:N1} MB");
            var error = info.IsReadOnly ? "This file is read-only, so its tags can’t be changed."
                : !file.Writeable ? "This file’s tags can’t be changed." : null;
            return new(tags, string.Join("  ·  ", summary), error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TagLib.UnsupportedFormatException
            or TagLib.CorruptFileException or ArgumentException or FormatException or NotSupportedException)
        {
            return new(tags, "", $"Could not read the file’s tags. {ex.Message}");
        }
    }
}

/// <summary>
/// One field shown with its audio file value beside its database value.
/// </summary>
public sealed partial class TrackPropertyRow : ObservableObject
{
    private readonly string _originalFile;
    private readonly string _originalDatabase;
    private readonly string? _indexedFileName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDifferent), nameof(CanCopyToFile))]
    private string _fileValue;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDifferent), nameof(CanCopyToFile))]
    private string _databaseValue;

    internal TrackPropertyRow(string label, string file, string database, bool fileEditable, string? indexedFileName = null)
    {
        Label = label;
        _fileValue = _originalFile = file;
        _databaseValue = _originalDatabase = database;
        _indexedFileName = indexedFileName;
        IsFileEditable = fileEditable;
    }

    public string Label { get; }

    public bool IsFileEditable { get; }

    public bool IsDifferent => Clean(FileValue) != Clean(DatabaseValue);

    public bool CanCopyToFile => IsDifferent && IsFileEditable;

    public string FileFieldName => $"{Label} in the audio file";

    public string DatabaseFieldName => $"{Label} in the database";

    public string CopyToDatabaseName => $"Copy {Label.ToLowerInvariant()} to the database";

    public string CopyToFileName => $"Copy {Label.ToLowerInvariant()} to the audio file";

    internal bool IsFileMissing => IsFileEditable && Clean(FileValue).Length == 0;

    /// <summary>
    /// Gets whether the database has no value, or only the one the indexer took from an untagged file's name.
    /// </summary>
    internal bool IsDatabaseMissing => Clean(DatabaseValue).Length == 0
        || (_originalFile.Length == 0 && DatabaseValue == _originalDatabase && DatabaseValue == _indexedFileName);

    internal string? FileChange => Change(FileValue, _originalFile);

    internal string? DatabaseChange => Change(DatabaseValue, _originalDatabase);

    private static string? Change(string value, string original) =>
        Clean(value) == Clean(original) ? null : Clean(value);

    private static string Clean(string? value) => value?.Trim() ?? "";
}

/// <summary>
/// Compares and edits the metadata held by an audio file and by the database.
/// </summary>
public sealed class TrackProperties : ObservableObject
{
    private readonly TrackPropertyRow _title;
    private readonly TrackPropertyRow _artist;
    private readonly TrackPropertyRow _album;
    private readonly TrackPropertyRow _albumArtist;
    private readonly TrackPropertyRow _disc;
    private readonly TrackPropertyRow _number;
    private readonly TrackEdits _fromFileName;

    internal TrackProperties(Track track, AudioFileDetails file)
    {
        Track = track;
        FileSummary = file.Summary;
        FileError = file.Error;
        _fromFileName = FileNameTags.Parse(track.Path);
        var indexed = AudioFiles.FromFileName(track.Path);
        var editable = file.Error is null;
        Rows =
        [
            _title = new("Title", file.Tags.Title, track.Title, editable, indexed.Title),
            _artist = new("Artist", file.Tags.Artist, track.Artist, editable, indexed.Artist),
            _album = new("Album", file.Tags.Album, track.Album, editable, indexed.Album),
            _albumArtist = new("Album artist", file.Tags.AlbumArtist, track.AlbumArtist, editable),
            _disc = new("Disc number", NumberText(file.Tags.Disc), NumberText(track.Disc), editable),
            _number = new("Track number", NumberText(file.Tags.Number), NumberText(track.TrackNumber), editable)
        ];
        foreach (var row in Rows)
        {
            row.PropertyChanged += RowChanged;
        }
    }

    internal Track Track { get; }

    public IReadOnlyList<TrackPropertyRow> Rows { get; }

    public string FilePath => Track.Path;

    public string FileSummary { get; }

    public string? FileError { get; }

    public bool IsFileEditable => FileError is null;

    public bool CanFillFromFileName => FileNameValues().Any();

    public bool HasChanges => Rows.Any(row => row.FileChange is not null || row.DatabaseChange is not null);

    public string Summary
    {
        get
        {
            var different = Rows.Count(row => row.IsDifferent);
            var file = Rows.Count(row => row.FileChange is not null);
            var database = Rows.Count(row => row.DatabaseChange is not null);
            var comparison = different switch
            {
                0 => "The file and database match.",
                1 => "1 field differs.",
                _ => $"{different} fields differ."
            };
            return file + database == 0 ? comparison
                : $"{comparison} Unsaved changes: {file} in the file, {database} in the database.";
        }
    }

    /// <summary>
    /// Copies the file's values to the database, skipping blanks so they can't erase anything.
    /// </summary>
    internal void CopyAllToDatabase()
    {
        foreach (var row in Rows.Where(row => !string.IsNullOrWhiteSpace(row.FileValue)))
        {
            row.DatabaseValue = row.FileValue;
        }
    }

    /// <summary>
    /// Copies the database's values to the file, skipping blanks so they can't erase anything.
    /// </summary>
    internal void CopyAllToFile()
    {
        foreach (var row in Rows.Where(row => row.IsFileEditable && !string.IsNullOrWhiteSpace(row.DatabaseValue)))
        {
            row.FileValue = row.DatabaseValue;
        }
    }

    internal void FillFromFileName()
    {
        // Take the whole plan first because each assignment changes which fields count as missing.
        foreach (var (row, toFile, value) in FileNameValues().ToArray())
        {
            if (toFile)
            {
                row.FileValue = value;
            }
            else
            {
                row.DatabaseValue = value;
            }
        }
    }

    /// <summary>
    /// Validates the pending values and collects the fields that changed on each side.
    /// </summary>
    /// <returns>A message that describes the first problem, or null when the edits are valid.</returns>
    internal string? TryReadEdits(out TrackEdits file, out TrackEdits database)
    {
        file = database = new(null, null, null, null, null, null);
        if (_title.DatabaseChange is { Length: 0 })
        {
            return "Enter a title for the database.";
        }
        foreach (var row in new[] { _disc, _number })
        {
            if (!IsNumber(row.FileChange) || !IsNumber(row.DatabaseChange))
            {
                return $"{row.Label} must be a whole number, or blank.";
            }
        }
        file = new(_title.FileChange, _artist.FileChange, _album.FileChange, _albumArtist.FileChange,
            ReadNumber(_disc.FileChange), ReadNumber(_number.FileChange));
        database = new(_title.DatabaseChange, _artist.DatabaseChange, _album.DatabaseChange, _albumArtist.DatabaseChange,
            ReadNumber(_disc.DatabaseChange), ReadNumber(_number.DatabaseChange));
        return null;
    }

    private IEnumerable<(TrackPropertyRow Row, bool ToFile, string Value)> FileNameValues()
    {
        (TrackPropertyRow Row, string? Value)[] parsed =
        [
            (_title, _fromFileName.Title), (_artist, _fromFileName.Artist), (_album, _fromFileName.Album),
            (_disc, _fromFileName.Disc?.ToString(CultureInfo.InvariantCulture)),
            (_number, _fromFileName.TrackNumber?.ToString(CultureInfo.InvariantCulture))
        ];
        var fillFile = _title.IsFileMissing || _artist.IsFileMissing;
        var fillDatabase = _title.IsDatabaseMissing || _artist.IsDatabaseMissing;
        foreach (var (row, value) in parsed)
        {
            if (value is null)
            {
                continue;
            }
            if (fillFile && row.IsFileMissing)
            {
                yield return (row, true, value);
            }
            if (fillDatabase && row.IsDatabaseMissing && row.DatabaseValue != value)
            {
                yield return (row, false, value);
            }
        }
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanFillFromFileName));
    }

    private static string NumberText(int value) => value > 0 ? value.ToString(CultureInfo.InvariantCulture) : "";

    private static bool IsNumber(string? value) => string.IsNullOrEmpty(value)
        || int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static int? ReadNumber(string? value) => value is null ? null
        : value.Length == 0 ? 0 : int.Parse(value, CultureInfo.InvariantCulture);
}

public partial class VaultViewModel
{
    internal async Task<TrackProperties> LoadTrackPropertiesAsync(Track track)
    {
        var current = await FindScriptTrackAsync(track.Id, track.Path);
        var file = await Task.Run(() => AudioFileDetails.Read(current.Path), _lifetime.Token);
        return new(current, file);
    }

    /// <summary>
    /// Saves separate edits to the audio file and database. A failed file write leaves both unchanged.
    /// </summary>
    internal async Task SaveTrackPropertiesAsync(Track track, TrackEdits file, TrackEdits database)
    {
        EnsureScriptCatalogReady();
        var token = _lifetime.Token;
        await _scriptTrackSaves.WaitAsync(token);
        try
        {
            if (!file.IsEmpty)
            {
                await AudioTagFile.WriteScriptTagsAsync(track.Path, file,
                    commit => CommitAudioFileAsync(track, commit, token),
                    (replace, stamp, fileChange) => _store.SaveScriptTrack(
                        track, database, audit: false, token, stamp, fileChange, replace), token);
            }
            else if (!database.IsEmpty)
            {
                await Task.Run(() => _store.SaveScriptTrack(track, database, audit: false, token), token);
            }
        }
        finally
        {
            _scriptTrackSaves.Release();
        }
        Status = "Song properties saved.";
        // The edits are stored, so a refresh problem belongs in the status bar, not in the save result.
        await RunUiAsync(() => RefreshArtworkAsync(track));
    }
}
