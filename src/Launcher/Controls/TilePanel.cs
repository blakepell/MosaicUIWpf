/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace Launcher.Controls;

/// <summary>
/// Arranges tiles in a grid of fixed size. Tiles past the last row continue below it, on the next page, and tiles
/// slide to their new cells when the order changes.
/// </summary>
public sealed class TilePanel : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(TilePanel), new FrameworkPropertyMetadata(6, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(int), typeof(TilePanel), new FrameworkPropertyMetadata(5, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(
        nameof(TileHeight), typeof(double), typeof(TilePanel), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private static readonly DependencyProperty CellProperty = DependencyProperty.RegisterAttached(
        "Cell", typeof(Rect), typeof(TilePanel), new PropertyMetadata(Rect.Empty));

    public int Columns
    {
        get => (int)this.GetValue(ColumnsProperty);
        set => this.SetValue(ColumnsProperty, value);
    }

    public int Rows
    {
        get => (int)this.GetValue(RowsProperty);
        set => this.SetValue(RowsProperty, value);
    }

    public double TileHeight
    {
        get => (double)this.GetValue(TileHeightProperty);
        set => this.SetValue(TileHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? this.Columns * this.TileHeight : availableSize.Width;
        var cell = new Size(width / this.Columns, this.TileHeight);

        foreach (UIElement child in this.InternalChildren)
        {
            child.Measure(cell);
        }

        // Only one page counts toward the size. The others are drawn outside it, and the viewport clips them.
        return new Size(width, this.Rows * this.TileHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var layout = new TileLayout(finalSize.Width / this.Columns, this.TileHeight, this.Columns, this.Rows);
        var hadTiles = this.InternalChildren.Cast<UIElement>().Any(x => !((Rect)x.GetValue(CellProperty)).IsEmpty);

        for (int i = 0; i < this.InternalChildren.Count; i++)
        {
            var child = this.InternalChildren[i];
            var previous = (Rect)child.GetValue(CellProperty);
            var cell = layout.GetCell(i);
            child.Arrange(cell);

            if (previous == cell)
            {
                continue;
            }

            child.SetValue(CellProperty, cell);
            if (previous.IsEmpty)
            {
                if (hadTiles && Motion.IsEnabled)
                {
                    child.Opacity = 0;
                    Motion.Animate(child, OpacityProperty, 1, 220);
                }
            }
            else if (previous.Size == cell.Size)
            {
                Slide(child, previous, cell);
            }
            else
            {
                child.RenderTransform = Transform.Identity;
            }
        }

        return finalSize;
    }

    /// <summary>
    /// Starts a tile at the place it was last drawn, which can be partway through an earlier slide.
    /// </summary>
    private static void Slide(UIElement child, Rect from, Rect to)
    {
        if (child.RenderTransform is not TranslateTransform { IsFrozen: false } offset)
        {
            child.RenderTransform = offset = new TranslateTransform();
        }

        double x = from.X + offset.X - to.X, y = from.Y + offset.Y - to.Y;
        Motion.Set(offset, TranslateTransform.XProperty, x);
        Motion.Set(offset, TranslateTransform.YProperty, y);
        Motion.Animate(offset, TranslateTransform.XProperty, 0, 260);
        Motion.Animate(offset, TranslateTransform.YProperty, 0, 260);
    }
}
