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
using Launcher.Models;
using Xunit;

namespace Launcher.Tests;

public class TileLayoutTests
{
    private static readonly TileLayout Layout = new(100, 100, 4, 3);

    private static DropIntent Intent(double x, double y, int current, int count = 10, int page = 0, bool canCombine = true)
    {
        return Layout.GetIntent(new Point(x, y), page, count, current, _ => canCombine);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(12, 1)]
    [InlineData(13, 2)]
    [InlineData(25, 3)]
    public void PagesHoldAllItems(int count, int pages) => Assert.Equal(pages, Layout.GetPageCount(count));

    [Fact]
    public void NextPageContinuesBelow() => Assert.Equal(new Rect(100, 300, 100, 100), Layout.GetCell(13));

    [Fact]
    public void MiddleOfATileCombines() => Assert.Equal(new DropIntent(DropAction.Combine, 5), Intent(150, 150, 0));

    [Fact]
    public void MiddleInsertsWhenItCannotCombine() => Assert.Equal(DropAction.Insert, Intent(140, 150, 0, canCombine: false).Action);

    [Fact]
    public void OwnTileDoesNothing() => Assert.Equal(DropAction.None, Intent(150, 150, 5).Action);

    [Theory]
    [InlineData(210, 0, 1)] // Left edge of tile 2, dragging 0: goes between 1 and 2.
    [InlineData(290, 0, 2)] // Right edge of tile 2.
    [InlineData(210, 3, 2)] // Dragging backward.
    [InlineData(210, -1, 2)] // From another program.
    public void EdgesInsertBeside(double x, int current, int expected)
    {
        Assert.Equal(new DropIntent(DropAction.Insert, expected), Intent(x, 50, current));
    }

    [Fact]
    public void EdgeNextToOwnTileDoesNothing() => Assert.Equal(DropAction.None, Intent(210, 50, 1).Action);

    [Theory]
    [InlineData(0, 9)]
    [InlineData(-1, 10)]
    public void EmptyCellsMeanTheEnd(int current, int expected)
    {
        Assert.Equal(new DropIntent(DropAction.Insert, expected), Intent(350, 250, current));
    }

    [Fact]
    public void PositionsAreRelativeToThePage() => Assert.Equal(new DropIntent(DropAction.Combine, 12), Intent(50, 50, 0, 20, 1));

    [Fact]
    public void PointsOutsideUseTheNearestCell() => Assert.Equal(new DropIntent(DropAction.Insert, 0), Intent(-40, -40, 3));
}
