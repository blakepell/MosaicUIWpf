/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Runtime.CompilerServices;
using Mosaic.UI.Wpf.Themes;

namespace Mosaic.UI.Wpf.Tests
{
    /// <summary>
    /// Registers the <see cref="ThemeManager"/> singleton before any test runs. Test classes run in parallel, and
    /// two that create the first manager at the same moment would otherwise both try to register it.
    /// </summary>
    internal static class ThemeManagerSetup
    {
        [ModuleInitializer]
        internal static void Initialize()
        {
            _ = new ThemeManager();
        }
    }
}
