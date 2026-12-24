/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace Mosaic.UI.Wpf.Themes
{
    /// <summary>
    /// Specifies where the Acrylic theme finds its image when <see cref="ThemeManager.AcrylicImage"/> is not set.
    /// </summary>
    public enum AcrylicBackdropSource
    {
        /// <summary>
        /// Uses the current desktop wallpaper, or the Windows accent color when there is no readable wallpaper.
        /// </summary>
        DesktopWallpaper,
        /// <summary>
        /// Uses a gradient that is created from the Windows accent color.
        /// </summary>
        SystemAccent
    }
}
