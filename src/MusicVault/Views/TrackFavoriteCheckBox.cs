/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Mosaic.UI.Wpf.Controls;

namespace MusicVault;

/// <summary>
/// Distinguishes user-requested toggles from updates to the bound favorite state.
/// </summary>
public sealed class TrackFavoriteCheckBox : FavoriteCheckBox
{
    /// <summary>
    /// Occurs when the track is toggled via mouse, keyboard, or UI Automation.
    /// </summary>
    public event EventHandler? Toggled;

    /// <inheritdoc />
    protected override void OnToggle()
    {
        base.OnToggle();
        Toggled?.Invoke(this, EventArgs.Empty);
    }
}
