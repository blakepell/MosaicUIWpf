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
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Themes;

namespace MusicVault;

/// <summary>
/// Creates the brushes that carry the Now Playing screen's look through the main window.
/// </summary>
internal static class VaultPalette
{
    private static readonly Color Ink = Color.FromRgb(0x10, 0x10, 0x14);

    internal static bool IsLight(MosaicThemeMode theme) => theme == MosaicThemeMode.Light;

    /// <summary>
    /// Gets a value that indicates whether a theme shows the artwork. High contrast keeps its plain, opaque surfaces.
    /// </summary>
    internal static bool ShowsArtwork(MosaicThemeMode theme) => theme != MosaicThemeMode.HighContrast;

    /// <summary>
    /// Returns the resources to merge into the window's shell. They override Mosaic's opaque surfaces only there,
    /// so menus, tooltips, and dialogs keep the theme's own surfaces.
    /// </summary>
    /// <param name="theme">The active Mosaic theme.</param>
    /// <param name="accent">The accent color chosen from the artwork.</param>
    /// <param name="token">Finds one of the theme's own resources.</param>
    internal static ResourceDictionary Create(MosaicThemeMode theme, Color accent, Func<object, object?> token)
    {
        var palette = new ResourceDictionary();
        if (!ShowsArtwork(theme))
        {
            palette["ArtAccent"] = token(MosaicTheme.AccentBrush);
            palette["StageOnAccent"] = token(MosaicTheme.WindowBackgroundBrush);
            palette["StagePrimary"] = palette["StageSecondary"] = palette["StageTertiary"] = palette["StageHalo"] =
                palette["StageThumb"] = palette["StageTrack"] = palette["VaultLine"] = token(MosaicTheme.WindowForegroundBrush);
            palette["VaultCard"] = palette["VaultInset"] = palette["VaultShade"] = palette["VaultBar"] =
                token(MosaicTheme.ControlBackgroundBrush);
            palette["VaultHover"] = token(MosaicTheme.ControlHoverBackgroundBrush);
            palette["VaultSelected"] = token(MosaicTheme.SidebarSelectedBackgroundBrush);
            return palette;
        }

        var light = IsLight(theme);
        // A light backdrop needs a deep version of the accent. Controls with white check marks need it in every theme.
        var deep = NowPlayingArt.Deepen(accent);
        var bright = light ? deep : accent;
        var tint = light ? Colors.Black : Colors.White;

        palette["ArtAccent"] = Brush(bright);
        palette["StageOnAccent"] = Brush(light ? Colors.White : Ink);
        palette["StagePrimary"] = Tint(light ? 0.88 : 1);
        palette["StageSecondary"] = Tint(light ? 0.72 : 0.8);
        palette["StageTertiary"] = Tint(light ? 0.64 : 0.65);
        palette["StageHalo"] = Brush(tint);
        palette["StageThumb"] = Brush(light ? deep : Colors.White);
        palette["StageTrack"] = Tint(light ? 0.18 : 0.25);
        palette["VaultCard"] = light ? Brush(Colors.White, 0.5) : Tint(0.07);
        palette["VaultInset"] = light ? Brush(Colors.White, 0.62) : Brush(Colors.Black, 0.3);
        palette["VaultHover"] = Tint(0.07);
        palette["VaultSelected"] = Tint(light ? 0.1 : 0.125);
        palette["VaultLine"] = Tint(0.1);
        palette["VaultShade"] = light ? Brush(Colors.White, 0.85) : Brush(Colors.Black, 0.6);
        palette["VaultBar"] = light ? Brush(Colors.White, 0.45) : Brush(Colors.Black, 0.28);

        palette[MosaicTheme.AccentColor] = deep;
        palette[MosaicTheme.AccentBrush] = Brush(deep);
        palette[MosaicTheme.AccentBorderBrush] = Brush(deep);
        palette[MosaicTheme.ControlSelectedBorderBrush] = Brush(bright);
        palette[MosaicTheme.SidebarSelectedBackgroundBrush] = palette["VaultSelected"];
        palette[MosaicTheme.ControlTextSecondaryForegroundBrush] = palette["StageTertiary"];
        palette[MosaicTheme.ControlBackgroundLightBrush] = Tint(0.1);
        palette[MosaicTheme.ControlTextBackgroundBrush] = palette["VaultInset"];
        palette[MosaicTheme.ControlBorderBrush] = Tint(0.14);
        palette[MosaicTheme.ControlHoverBorderBrush] = Tint(0.35);
        palette[MosaicTheme.ControlSeparatorBrush] = palette["VaultLine"];
        palette[MosaicTheme.SettingsItemSeparatorBrush] = palette["VaultLine"];
        palette[MosaicTheme.ButtonCornerRadius] = new CornerRadius(8);

        palette["Button.Static.Background"] = Tint(0.1);
        palette["Button.Static.Border"] = Brushes.Transparent;
        palette["Button.MouseOver.Background"] = Tint(0.18);
        palette["Button.MouseOver.Border"] = Brushes.Transparent;
        palette["Button.Pressed.Background"] = Tint(0.25);
        palette["Button.Pressed.Border"] = Brushes.Transparent;
        palette["Button.Disabled.Background"] = Tint(0.05);
        palette["Button.Disabled.Border"] = Brushes.Transparent;
        palette["Button.Disabled.Foreground"] = Tint(0.4);
        palette["ComboBox.Static.Background"] = palette["VaultInset"];
        palette["ComboBox.MouseOver.Background"] = Tint(0.18);
        palette["ComboBox.MouseOver.Border"] = Tint(0.35);
        palette["ComboBox.Pressed.Background"] = Tint(0.25);
        palette["ComboBox.Pressed.Border"] = Tint(0.35);
        foreach (var state in new[] { "Static", "MouseOver", "Pressed", "Disabled" })
        {
            palette[$"ScrollBar.{state}.Background"] = Brushes.Transparent;
            palette[$"ScrollBar.{state}.Border"] = Brushes.Transparent;
        }
        palette["ScrollBar.Static.Thumb"] = Tint(0.25);
        palette["ScrollBar.MouseOver.Thumb"] = Tint(0.4);
        palette["ScrollBar.Pressed.Thumb"] = Tint(0.55);
        return palette;

        SolidColorBrush Tint(double opacity) => Brush(tint, opacity);
    }

    private static SolidColorBrush Brush(Color color, double opacity = 1)
    {
        color.A = (byte)Math.Round(255 * opacity);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
