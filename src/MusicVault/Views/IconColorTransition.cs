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
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MusicVault;

/// <summary>
/// Transitions an icon's foreground to the color selected by its template.
/// </summary>
public static class IconColorTransition
{
    /// <summary>
    /// Identifies the target color for a text glyph.
    /// </summary>
    public static readonly DependencyProperty ColorProperty = DependencyProperty.RegisterAttached(
        "Color", typeof(Color?), typeof(IconColorTransition), new PropertyMetadata(null, OnColorChanged));

    /// <summary>
    /// Gets the target color for a text glyph.
    /// </summary>
    public static Color? GetColor(TextBlock glyph) => (Color?)glyph.GetValue(ColorProperty);

    /// <summary>
    /// Sets the target color for a text glyph.
    /// </summary>
    public static void SetColor(TextBlock glyph, Color? value) => glyph.SetValue(ColorProperty, value);

    private static void OnColorChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock glyph || e.NewValue is not Color target)
        {
            return;
        }

        var previous = glyph.Foreground as SolidColorBrush;
        var brush = new SolidColorBrush(target);
        if (e.OldValue is Color && previous is not null && glyph.IsLoaded && SystemParameters.ClientAreaAnimation)
        {
            // Start at the displayed color so reversing direction mid-fade stays smooth.
            brush.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(previous.Color, target, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop });
        }
        glyph.Foreground = brush;
    }
}
