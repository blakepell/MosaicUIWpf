/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Text.Json.Serialization;
using System.Windows;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Common;
using Mosaic.UI.Wpf.Interfaces;

namespace MusicVault;

/// <summary>
/// Hosts Music Vault and its Mosaic resources.
/// </summary>
public partial class App : MosaicApp<AppSettings, VaultViewModel>
{
    private void App_OnStartup(object sender, StartupEventArgs e)
    {
        AppFolder = @"Apps\MusicVault";
        ProgId = "Mosaic_MusicVault";
        base.OnStartup(e);
    }

    private void App_OnExit(object sender, ExitEventArgs e) => base.OnExit(e);
}

/// <summary>
/// Stores Music Vault's workstation preferences.
/// </summary>
public sealed class AppSettings : IAppSettings
{
    internal const int DefaultRecentlyPlayedLimit = 18;

    [JsonIgnore]
    public string? ApplicationDataFolder { get; set; }

    [JsonIgnore]
    public LocalSettings? ClientSettings { get; set; }

    /// <summary>
    /// Gets or sets the color theme. Music Vault offers only Light and Dark, so any other saved theme becomes Dark.
    /// </summary>
    // Earlier builds saved a fixed "Theme" value before Music Vault offered a theme choice.
    [JsonPropertyName("PreferredTheme")]
    public MosaicThemeMode Theme
    {
        get;
        set => field = value == MosaicThemeMode.Light ? MosaicThemeMode.Light : MosaicThemeMode.Dark;
    } = MosaicThemeMode.Dark;

    public double Volume { get; set; } = 0.7;

    public bool Shuffle { get; set; }

    public RepeatMode Repeat { get; set; }

    public bool HideNowPlayingArtwork { get; set; }

    /// <summary>
    /// Gets or sets a value that indicates whether the playback bar draws a spectrum analyzer behind its controls.
    /// </summary>
    public bool ShowSpectrumBackground { get; set; } = true;

    /// <summary>
    /// Gets or sets a value that indicates whether script track edits are written to the audit ledger.
    /// </summary>
    public bool AuditScriptTrackChanges { get; set; }

    public int RecentlyPlayedLimit { get; set; } = DefaultRecentlyPlayedLimit;

    public string? PlaylistExportFolder { get; set; }

    /// <summary>
    /// Gets or sets the last confirmed folder for each file or folder picker.
    /// </summary>
    public Dictionary<string, string> DialogFolders { get; set; } = new();

    /// <summary>
    /// Gets or sets the order of playlists in the sidebar.
    /// </summary>
    public PlaylistSortOrder PlaylistSort { get; set; }

    public double? NavigationWidth { get; set; }

    public double? QueueWidth { get; set; }

    public WindowPlacement? WindowPlacement { get; set; }
}

/// <summary>
/// Determines how Music Vault orders playlists in the sidebar.
/// </summary>
public enum PlaylistSortOrder
{
    /// <summary>
    /// Orders playlists by name.
    /// </summary>
    Alphabetical,

    /// <summary>
    /// Orders playlists by when they were last played, most recent first.
    /// </summary>
    LastPlayed,

    /// <summary>
    /// Orders playlists by the number of times they were played, highest first.
    /// </summary>
    MostPlayed
}

/// <summary>
/// The normal window bounds in screen pixels and whether the window was maximized.
/// </summary>
public sealed record WindowPlacement(int Left, int Top, int Right, int Bottom, bool IsMaximized);
