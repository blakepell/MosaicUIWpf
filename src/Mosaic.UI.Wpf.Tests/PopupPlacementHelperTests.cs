/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Mosaic.UI.Wpf.Common;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using Xunit;

namespace Mosaic.UI.Wpf.Tests
{
    /// <summary>
    /// Tests for <see cref="PopupPlacementHelper"/>, which keeps menu drop downs aligned to the leading edge of
    /// their header regardless of <see cref="SystemParameters.MenuDropAlignment"/>.
    /// </summary>
    public class PopupPlacementHelperTests
    {
        private static void RunSta(Action action)
        {
            Exception? failure = null;

            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        [Fact]
        public void GetDropDownPlacements_PrefersBelowThenAbove_AlignedToLeadingEdge()
        {
            var placements = PopupPlacementHelper.GetDropDownPlacements(new Size(200, 300), new Size(40, 22), new Point(0, 0));

            Assert.Equal(2, placements.Length);
            Assert.Equal(new Point(0, 22), placements[0].Point);
            Assert.Equal(new Point(0, -300), placements[1].Point);
            Assert.All(placements, p => Assert.Equal(PopupPrimaryAxis.Horizontal, p.PrimaryAxis));
        }

        [Fact]
        public void GetDropDownPlacements_AppliesOffsets()
        {
            var placements = PopupPlacementHelper.GetDropDownPlacements(new Size(200, 300), new Size(40, 22), new Point(5, 3));

            Assert.Equal(new Point(5, 25), placements[0].Point);
            Assert.Equal(new Point(5, -303), placements[1].Point);
        }

        [Fact]
        public void IgnoreMenuDropAlignment_SwitchesPopupToCustomPlacement_AndRestores()
        {
            RunSta(() =>
            {
                var popup = new Popup();

                PopupPlacementHelper.SetIgnoreMenuDropAlignment(popup, true);

                Assert.Equal(PlacementMode.Custom, popup.Placement);
                Assert.NotNull(popup.CustomPopupPlacementCallback);

                PopupPlacementHelper.SetIgnoreMenuDropAlignment(popup, false);

                Assert.Equal(PlacementMode.Bottom, popup.Placement);
                Assert.Null(popup.CustomPopupPlacementCallback);
            });
        }
    }
}
