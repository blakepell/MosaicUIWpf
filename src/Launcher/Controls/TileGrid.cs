/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Collections.Specialized;
using System.Windows.Automation;

namespace Launcher.Controls;

/// <summary>
/// Shows launch items as tiles on pages that scroll vertically, with a bubble for each page below them.
/// </summary>
[TemplatePart(Name = PartViewport, Type = typeof(FrameworkElement))]
[TemplatePart(Name = PartScroller, Type = typeof(FrameworkElement))]
[TemplatePart(Name = PartBubbles, Type = typeof(Panel))]
[TemplatePart(Name = PartCaret, Type = typeof(FrameworkElement))]
public sealed class TileGrid : ItemsControl
{
    private const string PartViewport = "PART_Viewport";
    private const string PartScroller = "PART_Scroller";
    private const string PartBubbles = "PART_Bubbles";
    private const string PartCaret = "PART_Caret";
    private const int PageDuration = 380;

    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(TileGrid), new FrameworkPropertyMetadata(6, OnLayoutChanged));

    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(int), typeof(TileGrid), new FrameworkPropertyMetadata(5, OnLayoutChanged));

    public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register(
        nameof(TileHeight), typeof(double), typeof(TileGrid), new FrameworkPropertyMetadata(100.0, OnLayoutChanged));

    public static readonly DependencyProperty PageIndexProperty = DependencyProperty.Register(
        nameof(PageIndex), typeof(int), typeof(TileGrid), new FrameworkPropertyMetadata(0, OnPageIndexChanged, CoercePageIndex));

    private FrameworkElement? _viewport;
    private FrameworkElement? _scroller;
    private FrameworkElement? _caret;
    private Panel? _bubbles;
    private int _wheelDelta;
    private long _lastWheelPage;

    static TileGrid()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(TileGrid), new FrameworkPropertyMetadata(typeof(TileGrid)));
    }

    public TileGrid()
    {
        this.AddHandler(RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler(this.Tile_OnRequestBringIntoView));
    }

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

    /// <summary>
    /// Gets or sets the index of the visible page.
    /// </summary>
    public int PageIndex
    {
        get => (int)this.GetValue(PageIndexProperty);
        set => this.SetValue(PageIndexProperty, value);
    }

    public int PageCount => this.Layout.GetPageCount(this.Items.Count);

    private TileLayout Layout => new(Math.Max(1, _viewport?.ActualWidth ?? 1) / this.Columns, this.TileHeight, this.Columns, this.Rows);

    /// <summary>
    /// Shows a page without scrolling to it.
    /// </summary>
    public void JumpToPage(int page)
    {
        this.PageIndex = page;
        this.ScrollToPage(0);
    }

    /// <summary>
    /// Returns what dropping an item at the pointer would do.
    /// </summary>
    /// <param name="pointer">The pointer's position in this control.</param>
    /// <param name="dragged">The dragged item, or <see langword="null"/> when it comes from another program.</param>
    /// <param name="canCombine">Returns whether the dragged item can be combined with another one.</param>
    public DropIntent GetIntent(Point pointer, LaunchItem? dragged, Func<LaunchItem, bool> canCombine)
    {
        var point = _viewport is null ? pointer : this.TranslatePoint(pointer, _viewport);
        var current = dragged is null ? -1 : this.Items.IndexOf(dragged);
        return this.Layout.GetIntent(point, this.PageIndex, this.Items.Count, current, i => canCombine((LaunchItem)this.Items[i]!));
    }

    /// <summary>
    /// Returns -1 when the pointer is at the top edge of the tiles, 1 when it is at the bottom edge, and 0 between them.
    /// </summary>
    public int GetEdge(Point pointer)
    {
        const double edge = 20;
        var y = _viewport is null ? pointer.Y : this.TranslatePoint(pointer, _viewport).Y;
        return y < edge ? -1 : y > this.Layout.PageHeight - edge ? 1 : 0;
    }

    /// <summary>
    /// Marks where an item from another program would be inserted, or hides the mark when the index is -1.
    /// </summary>
    public void ShowCaret(int index)
    {
        if (_caret is null)
        {
            return;
        }

        _caret.Visibility = index < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (index >= 0)
        {
            var cell = this.Layout.GetCell(index);
            _caret.Height = cell.Height * 0.7;
            Canvas.SetLeft(_caret, Math.Max(0, cell.X - _caret.Width / 2));
            Canvas.SetTop(_caret, cell.Y + cell.Height * 0.15);
        }
    }

    /// <summary>
    /// Moves the keyboard focus to an item's tile.
    /// </summary>
    public void FocusItem(int index)
    {
        if (index >= 0 && index < this.Items.Count)
        {
            this.UpdateLayout();
            (this.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _viewport = this.GetTemplateChild(PartViewport) as FrameworkElement;
        _scroller = this.GetTemplateChild(PartScroller) as FrameworkElement;
        _bubbles = this.GetTemplateChild(PartBubbles) as Panel;
        _caret = this.GetTemplateChild(PartCaret) as FrameworkElement;

        if (_scroller is not null)
        {
            _scroller.RenderTransform = new TranslateTransform();
        }

        this.UpdatePages();
        this.ScrollToPage(0);
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);
        this.UpdatePages();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled = true;

        // Touchpads send many small steps, and keep sending them after the page has already turned.
        if (Environment.TickCount64 - _lastWheelPage < 250)
        {
            return;
        }

        _wheelDelta = Math.Sign(_wheelDelta) == -Math.Sign(e.Delta) ? e.Delta : _wheelDelta + e.Delta;
        if (Math.Abs(_wheelDelta) >= Mouse.MouseWheelDeltaForOneLine)
        {
            this.PageIndex -= Math.Sign(_wheelDelta);
            _wheelDelta = 0;
            _lastWheelPage = Environment.TickCount64;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled || e.Key is not (Key.PageUp or Key.PageDown))
        {
            return;
        }

        this.PageIndex += e.Key == Key.PageDown ? 1 : -1;
        this.FocusItem(this.PageIndex * this.Layout.PageSize);
        e.Handled = true;
    }

    private static void OnLayoutChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var grid = (TileGrid)d;
        grid.UpdatePages();
        grid.ScrollToPage(0);
    }

    private static object CoercePageIndex(DependencyObject d, object value) => Math.Clamp((int)value, 0, ((TileGrid)d).PageCount - 1);

    private static void OnPageIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var grid = (TileGrid)d;
        grid.ScrollToPage(PageDuration);
        grid.UpdateBubbles();
    }

    private void ScrollToPage(int duration)
    {
        if (_scroller?.RenderTransform is TranslateTransform offset)
        {
            Motion.Animate(offset, TranslateTransform.YProperty, -this.PageIndex * this.Layout.PageHeight, duration);
        }
    }

    /// <summary>
    /// Matches the bubbles to the number of pages, and leaves a page that no longer exists.
    /// </summary>
    private void UpdatePages()
    {
        this.PageIndex = Math.Min(this.PageIndex, this.PageCount - 1);

        if (_bubbles is null)
        {
            return;
        }

        while (_bubbles.Children.Count > this.PageCount)
        {
            _bubbles.Children.RemoveAt(_bubbles.Children.Count - 1);
        }

        while (_bubbles.Children.Count < this.PageCount)
        {
            var page = _bubbles.Children.Count;
            var bubble = new ToggleButton { ToolTip = $"Page {page + 1}" };
            bubble.SetResourceReference(StyleProperty, "PageBubble");
            AutomationProperties.SetName(bubble, $"Page {page + 1}");
            bubble.Click += (_, _) =>
            {
                this.PageIndex = page;
                this.UpdateBubbles();
            };
            _bubbles.Children.Add(bubble);
        }

        _bubbles.Visibility = this.PageCount > 1 ? Visibility.Visible : Visibility.Hidden;
        this.UpdateBubbles();
    }

    private void UpdateBubbles()
    {
        for (int i = 0; i < _bubbles?.Children.Count; i++)
        {
            ((ToggleButton)_bubbles.Children[i]).IsChecked = i == this.PageIndex;
        }
    }

    /// <summary>
    /// Turns to the page of a tile that received the keyboard focus.
    /// </summary>
    private void Tile_OnRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (e.TargetObject is DependencyObject target && this.ContainerFromElement(target) is { } container)
        {
            this.PageIndex = this.ItemContainerGenerator.IndexFromContainer(container) / this.Layout.PageSize;
        }

        e.Handled = true;
    }
}
