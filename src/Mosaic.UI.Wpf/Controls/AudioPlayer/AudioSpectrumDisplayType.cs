/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

// ReSharper disable CheckNamespace

namespace Mosaic.UI.Wpf.Controls
{
    /// <summary>
    /// Specifies how an <see cref="AudioPlayerSpectrumAnalyzer"/> displays the frequency spectrum.
    /// </summary>
    public enum AudioSpectrumDisplayType
    {
        /// <summary>
        /// Draws a vertical bar for each frequency band with optional peak markers.
        /// </summary>
        Bars,

        /// <summary>
        /// Draws layered flame contours that rise and fall with the frequency bands.
        /// </summary>
        Flames,

        /// <summary>
        /// Draws soft pools of color that pulse behind a translucent sheen.
        /// </summary>
        Acrylic
    }
}
