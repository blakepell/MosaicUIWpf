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
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Common;
using Mosaic.UI.Wpf.Controls;
using Mosaic.UI.Wpf.Interfaces;

namespace Launcher.Common;

/// <summary>
/// Specifies how the launcher appears and disappears.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LauncherAnimation>))]
public enum LauncherAnimation
{
    [EnumDisplayName("Slide Up / Slide Down")]
    Slide,

    [EnumDisplayName("Fade In / Fade Out")]
    Fade,

    [EnumDisplayName("No Animation")]
    None
}

/// <summary>
/// Specifies where on the screen the launcher opens.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LauncherPosition>))]
public enum LauncherPosition
{
    [EnumDisplayName("Bottom Center")]
    BottomCenter,

    [EnumDisplayName("Bottom Left")]
    BottomLeft,

    [EnumDisplayName("Center of Screen")]
    Center
}

/// <summary>
/// Specifies the size of the launcher's tiles and icons.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<TileSize>))]
public enum TileSize
{
    Small,
    Medium,
    Large
}

/// <summary>
/// Specifies where the acrylic backdrop's colors come from.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LauncherBackdrop>))]
public enum LauncherBackdrop
{
    [EnumDisplayName("Desktop Background")]
    Wallpaper,

    [EnumDisplayName("Windows Accent Color")]
    Accent,

    [EnumDisplayName("Custom Image")]
    Image
}

/// <summary>
/// Stores the launcher's items and preferences.
/// </summary>
public sealed class AppSettings : ObservableObject, IAppSettings
{
    internal const int MinColumns = 5, MaxColumns = 10, MinRows = 3, MaxRows = 8, MinNameLines = 1, MaxNameLines = 3;

    [JsonIgnore]
    public string? ApplicationDataFolder { get; set; }

    [JsonIgnore]
    public LocalSettings? ClientSettings { get; set; }

    /// <summary>
    /// Gets the color theme, which is always Acrylic. The setter exists for <see cref="IAppSettings"/> and does nothing.
    /// </summary>
    [JsonIgnore]
    public MosaicThemeMode Theme
    {
        get => MosaicThemeMode.Acrylic;
        set { }
    }

    /// <summary>
    /// Gets or sets the items in the launcher, in the order they are shown.
    /// </summary>
    public ObservableCollection<LaunchItem> Items { get; set => field = value ?? []; } = [];

    public LauncherAnimation Animation { get; set => this.SetProperty(ref field, value); }

    public LauncherPosition Position { get; set => this.SetProperty(ref field, value); }

    public TileSize TileSize { get; set => this.SetProperty(ref field, value); } = TileSize.Medium;

    public int Columns { get; set => this.SetProperty(ref field, Math.Clamp(value, MinColumns, MaxColumns)); } = 6;

    public int Rows { get; set => this.SetProperty(ref field, Math.Clamp(value, MinRows, MaxRows)); } = 5;

    public bool ShowLabels { get; set => this.SetProperty(ref field, value); } = true;

    /// <summary>
    /// Gets or sets how many lines a tile's name can wrap onto before it is cut off with an ellipsis, from 1 to 3.
    /// </summary>
    public int NameLines { get; set => this.SetProperty(ref field, Math.Clamp(value, MinNameLines, MaxNameLines)); } = 1;

    /// <summary>
    /// Gets or sets a value that indicates whether every tile shows its card. When <see langword="false"/>, a tile's
    /// card appears only while the pointer is over it.
    /// </summary>
    public bool ShowCards { get; set => this.SetProperty(ref field, value); } = true;

    public LauncherBackdrop Backdrop { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets the image to use when <see cref="Backdrop"/> is <see cref="LauncherBackdrop.Image"/>.
    /// </summary>
    public string? BackdropImage { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets how much black covers the backdrop, from 0 to 0.8.
    /// </summary>
    public double BackdropShade { get; set => this.SetProperty(ref field, Math.Clamp(value, 0, 0.8)); } = 0.15;

    /// <summary>
    /// Gets or sets the folder that the last custom icon was chosen from, which is where choosing the next one starts.
    /// </summary>
    public string? LastIconFolder { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets a value that indicates whether pressing <see cref="HotKey"/> opens the launcher.
    /// </summary>
    /// <remarks>The saved name is from before the keys could be changed, so earlier choices are kept.</remarks>
    [JsonPropertyName("OpenWithControlWindows")]
    public bool OpenWithHotKey { get; set => this.SetProperty(ref field, value); } = true;

    /// <summary>
    /// Gets or sets the keys that open the launcher.
    /// </summary>
    public HotKey HotKey { get; set => this.SetProperty(ref field, value ?? HotKey.Default); } = HotKey.Default;

    /// <summary>
    /// Gets or sets a value that indicates whether the launcher has a taskbar button while it is open. Its tray icon is
    /// always there.
    /// </summary>
    public bool ShowInTaskbar { get; set => this.SetProperty(ref field, value); }
}
