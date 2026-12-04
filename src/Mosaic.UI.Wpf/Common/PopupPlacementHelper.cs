/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows.Controls.Primitives;

namespace Mosaic.UI.Wpf.Common
{
    /// <summary>
    /// Attached properties that make a <see cref="Popup"/> drop down aligned to the leading edge of its
    /// placement target regardless of the Windows "handedness" setting.
    /// </summary>
    /// <remarks>
    /// WPF's <see cref="PlacementMode.Bottom"/> (and most other placement modes) consult
    /// <see cref="SystemParameters.MenuDropAlignment"/>. When Windows is set to "Right-handed" in Tablet PC
    /// Settings (the default on many touch and pen capable devices) that value is <c>true</c> and WPF aligns the
    /// popup's right edge with the target's right edge, so a menu opens to the left of "File" instead of beneath
    /// it. Because the value is per machine and can change at runtime, the problem appears only "sometimes".
    /// <see cref="PlacementMode.Custom"/> is the one mode WPF does not flip, so this helper switches the popup to a
    /// custom placement that always aligns the leading edges (left in left-to-right layouts, right in right-to-left
    /// layouts, because WPF mirrors the target's coordinate space).
    /// </remarks>
    public static class PopupPlacementHelper
    {
        /// <summary>
        /// Identifies the <c>IgnoreMenuDropAlignment</c> attached property.
        /// </summary>
        public static readonly DependencyProperty IgnoreMenuDropAlignmentProperty =
            DependencyProperty.RegisterAttached(
                "IgnoreMenuDropAlignment",
                typeof(bool),
                typeof(PopupPlacementHelper),
                new FrameworkPropertyMetadata(false, OnIgnoreMenuDropAlignmentChanged));

        /// <summary>
        /// Gets whether the popup ignores <see cref="SystemParameters.MenuDropAlignment"/> and drops down from its
        /// target's leading edge.
        /// </summary>
        /// <param name="popup">The popup to read the value from.</param>
        public static bool GetIgnoreMenuDropAlignment(Popup popup)
        {
            return (bool)popup.GetValue(IgnoreMenuDropAlignmentProperty);
        }

        /// <summary>
        /// Sets whether the popup ignores <see cref="SystemParameters.MenuDropAlignment"/> and drops down from its
        /// target's leading edge. When <c>true</c> the popup's <see cref="Popup.Placement"/> is set to
        /// <see cref="PlacementMode.Custom"/>; the popup opens below the target, or above it when there is not
        /// enough room below.
        /// </summary>
        /// <param name="popup">The popup to set the value on.</param>
        /// <param name="value">Whether to ignore the system menu drop alignment.</param>
        public static void SetIgnoreMenuDropAlignment(Popup popup, bool value)
        {
            popup.SetValue(IgnoreMenuDropAlignmentProperty, value);
        }

        private static void OnIgnoreMenuDropAlignmentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Popup popup)
            {
                return;
            }

            if ((bool)e.NewValue)
            {
                popup.CustomPopupPlacementCallback = PlaceDropDown;
                popup.Placement = PlacementMode.Custom;
            }
            else
            {
                if (popup.CustomPopupPlacementCallback == PlaceDropDown)
                {
                    popup.ClearValue(Popup.CustomPopupPlacementCallbackProperty);
                }

                popup.ClearValue(Popup.PlacementProperty);
            }
        }

        private static CustomPopupPlacement[] PlaceDropDown(Size popupSize, Size targetSize, Point offset)
        {
            return GetDropDownPlacements(popupSize, targetSize, offset);
        }

        /// <summary>
        /// Calculates the candidate placements for a drop down: first directly below the target, then directly
        /// above it. Both align the popup's leading edge with the target's leading edge. All values are in whatever
        /// units WPF passes to <see cref="CustomPopupPlacementCallback"/>, so the math is unit agnostic.
        /// </summary>
        /// <param name="popupSize">The size of the popup.</param>
        /// <param name="targetSize">The size of the placement target.</param>
        /// <param name="offset">The popup's horizontal and vertical offset.</param>
        public static CustomPopupPlacement[] GetDropDownPlacements(Size popupSize, Size targetSize, Point offset)
        {
            return
            [
                new CustomPopupPlacement(new Point(offset.X, targetSize.Height + offset.Y), PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(offset.X, -popupSize.Height - offset.Y), PopupPrimaryAxis.Horizontal)
            ];
        }
    }
}
