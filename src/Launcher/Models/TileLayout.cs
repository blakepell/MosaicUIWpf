/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace Launcher.Models;

/// <summary>
/// Specifies what dropping an item at a position would do.
/// </summary>
public enum DropAction
{
    /// <summary>
    /// The item is already there.
    /// </summary>
    None,

    /// <summary>
    /// The item is placed between two others.
    /// </summary>
    Insert,

    /// <summary>
    /// The item is combined with the one under the pointer.
    /// </summary>
    Combine
}

/// <summary>
/// Describes a drop.
/// </summary>
/// <param name="Action">What the drop does.</param>
/// <param name="Index">The index to insert at, or the index of the tile to combine with.</param>
public readonly record struct DropIntent(DropAction Action, int Index);

/// <summary>
/// Calculates tile positions for a grid that is divided into pages, which are stacked vertically.
/// </summary>
public readonly record struct TileLayout(double CellWidth, double CellHeight, int Columns, int Rows)
{
    /// <summary>
    /// The share of a tile's width, at each side, that places an item beside the tile instead of combining with it.
    /// </summary>
    private const double EdgeShare = 0.24;

    public int PageSize => Math.Max(1, this.Columns * this.Rows);

    public double PageHeight => this.Rows * this.CellHeight;

    public int GetPageCount(int itemCount) => Math.Max(1, (itemCount + this.PageSize - 1) / this.PageSize);

    public Rect GetCell(int index)
    {
        // Pages are whole rows, so rows simply continue from one page to the next.
        return new Rect(index % this.Columns * this.CellWidth, index / this.Columns * this.CellHeight, this.CellWidth, this.CellHeight);
    }

    /// <summary>
    /// Returns what a drop would do.
    /// </summary>
    /// <param name="point">The pointer's position on the visible page.</param>
    /// <param name="page">The index of the visible page.</param>
    /// <param name="count">The number of items in the grid.</param>
    /// <param name="current">The index of the dragged item, or -1 when it is not in the grid.</param>
    /// <param name="canCombine">Returns whether the dragged item can be combined with the tile at an index.</param>
    public DropIntent GetIntent(Point point, int page, int count, int current, Func<int, bool> canCombine)
    {
        var column = Math.Clamp((int)(point.X / this.CellWidth), 0, this.Columns - 1);
        var row = Math.Clamp((int)(point.Y / this.CellHeight), 0, this.Rows - 1);
        var slot = page * this.PageSize + row * this.Columns + column;

        if (slot == current)
        {
            return new DropIntent(DropAction.None, current);
        }

        int gap;
        if (slot >= count)
        {
            gap = count;
        }
        else
        {
            var across = point.X / this.CellWidth - column;
            if (across is > EdgeShare and < 1 - EdgeShare && canCombine(slot))
            {
                return new DropIntent(DropAction.Combine, slot);
            }

            gap = across < 0.5 ? slot : slot + 1;
        }

        // Taking the item out of the grid moves everything after it back by one.
        var index = current >= 0 && gap > current ? gap - 1 : gap;
        return index == current ? new DropIntent(DropAction.None, current) : new DropIntent(DropAction.Insert, index);
    }
}
