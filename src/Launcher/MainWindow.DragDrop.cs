/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Launcher.Controls;

namespace Launcher;

/// <summary>
/// Drags tiles to reorder, group, and remove them, and accepts files from other programs.
/// </summary>
/// <remarks>
/// Tiles are dragged with the mouse captured instead of with Windows drag and drop. Dropping one on the desktop or in
/// another program therefore only removes it, and never creates a copy there.
/// </remarks>
public partial class MainWindow
{
    private const int ReorderDelay = 130, LeaveFolderDelay = 320, PageDelay = 550;

    private readonly DispatcherTimer _dragTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
    private Point _pressedAt;
    private LaunchItem? _pressedItem;
    private DragSession? _drag;
    private LaunchItem? _dropTarget;
    private Hover<int> _edge;

    /// <summary>
    /// A value and how long it has stayed the same.
    /// </summary>
    private struct Hover<T>
    {
        private T _value;
        private long _since;

        /// <summary>
        /// Returns whether the value has been the same for a number of milliseconds.
        /// </summary>
        public bool HasRested(T value, int milliseconds)
        {
            if (_since == 0 || !EqualityComparer<T>.Default.Equals(_value, value))
            {
                _value = value;
                _since = Environment.TickCount64;
            }

            return Environment.TickCount64 - _since >= milliseconds;
        }

        public void Restart() => _since = 0;
    }

    /// <summary>
    /// A drag in progress. The item moves between collections as it is dragged, so its first position is kept.
    /// </summary>
    private sealed class DragSession(LaunchItem item, ObservableCollection<LaunchItem> origin, DragGhost ghost)
    {
        public LaunchItem Item { get; } = item;

        public ObservableCollection<LaunchItem> Origin { get; } = origin;

        public int OriginIndex { get; } = origin.IndexOf(item);

        public DragGhost Ghost { get; } = ghost;

        public Hover<(TileGrid, DropIntent)> Intent;

        public Hover<bool> OutsideFolder;
    }

    private void Tile_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(LauncherPanel);
        _pressedItem = GetItem(e.OriginalSource);
    }

    private void Tile_OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag is not null || _pressedItem is not { } item || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(LauncherPanel) - _pressedAt;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance * 1.5
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance * 1.5)
        {
            return;
        }

        this.BeginDrag(item);
        e.Handled = true;
    }

    private void BeginDrag(LaunchItem item)
    {
        _pressedItem = null;
        var ghost = new DragGhost(item, this);
        _drag = new DragSession(item, this.GetParent(item), ghost);

        // Taking the mouse from the tile's button also stops it from treating the drop as a click.
        if (!LauncherPanel.CaptureMouse())
        {
            this.EndDrag();
            return;
        }

        item.IsDragging = true;
        ghost.Show();
        ghost.FollowPointer();
        _dragTimer.Tick -= this.DragTimer_OnTick;
        _dragTimer.Tick += this.DragTimer_OnTick;
        _dragTimer.Start();
    }

    private void Panel_OnMouseMove(object sender, MouseEventArgs e)
    {
        _drag?.Ghost.FollowPointer();
    }

    /// <summary>
    /// Follows the pointer even while it rests, because resting is what moves tiles, turns pages, and leaves folders.
    /// </summary>
    private void DragTimer_OnTick(object? sender, EventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        drag.Ghost.FollowPointer();
        var isOutside = !this.IsPointerOverPanel();
        drag.Ghost.IsRemoving = isOutside;

        if (isOutside)
        {
            this.SetDropTarget(null);
            return;
        }

        if (_viewModel.OpenFolder is not null)
        {
            var isOutsideFolder = !IsPointerOver(FolderCard, 0);
            if (drag.OutsideFolder.HasRested(isOutsideFolder, LeaveFolderDelay) && isOutsideFolder)
            {
                this.LeaveFolder(drag);
            }

            if (isOutsideFolder)
            {
                this.SetDropTarget(null);
                return;
            }
        }

        var (grid, intent) = this.GetDragIntent(drag);
        this.TurnPageAtEdge(grid, Mouse.GetPosition(grid));
        this.SetDropTarget(intent.Action == DropAction.Combine ? (LaunchItem)grid.Items[intent.Index]! : null);

        // Tiles make room only when the pointer rests, so a tile does not run away while the pointer crosses its edge.
        if (drag.Intent.HasRested((grid, intent), ReorderDelay) && intent.Action == DropAction.Insert)
        {
            Move(drag.Item, (ObservableCollection<LaunchItem>)grid.ItemsSource, intent.Index);
        }
    }

    private (TileGrid Grid, DropIntent Intent) GetDragIntent(DragSession drag)
    {
        var grid = _viewModel.OpenFolder is null ? PinnedGrid : FolderGrid;
        return (grid, grid.GetIntent(Mouse.GetPosition(grid), drag.Item, _ => grid == PinnedGrid && !drag.Item.IsFolder));
    }

    private static void Move(LaunchItem item, ObservableCollection<LaunchItem> items, int index)
    {
        var current = items.IndexOf(item);
        index = Math.Min(index, items.Count - 1);

        if (current >= 0 && current != index)
        {
            items.Move(current, index);
        }
    }

    /// <summary>
    /// Moves the dragged item from the open folder to the launcher, and closes the folder.
    /// </summary>
    private void LeaveFolder(DragSession drag)
    {
        var folder = _viewModel.OpenFolder!;
        folder.Items.Remove(drag.Item);
        _viewModel.Items.Insert(_viewModel.Items.IndexOf(folder) + 1, drag.Item);
        drag.Intent.Restart();
        this.CloseFolder();
    }

    private void TurnPageAtEdge(TileGrid grid, Point pointer)
    {
        var edge = grid.GetEdge(pointer);
        if (_edge.HasRested(edge, PageDelay) && edge != 0)
        {
            grid.PageIndex += edge;
            _edge.Restart();
        }
    }

    private void SetDropTarget(LaunchItem? item)
    {
        if (ReferenceEquals(_dropTarget, item))
        {
            return;
        }

        if (_dropTarget is not null)
        {
            _dropTarget.IsDropTarget = false;
        }

        _dropTarget = item;
        if (item is not null)
        {
            item.IsDropTarget = true;
        }
    }

    private void Panel_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        e.Handled = true;
        if (!this.IsPointerOverPanel())
        {
            // Put it back first, so undo returns it to where it was before the drag.
            this.CancelDrag();
            this.RemoveItem(drag.Item);
            return;
        }

        if (_viewModel.OpenFolder is not null && !IsPointerOver(FolderCard, 0))
        {
            this.LeaveFolder(drag);
        }

        var (grid, intent) = this.GetDragIntent(drag);
        this.EndDrag();

        switch (intent.Action)
        {
            case DropAction.Combine:
                LauncherLibrary.Combine(_viewModel.Items, (LaunchItem)grid.Items[intent.Index]!, drag.Item);
                break;
            case DropAction.Insert:
                Move(drag.Item, (ObservableCollection<LaunchItem>)grid.ItemsSource, intent.Index);
                break;
        }

        LauncherLibrary.RemoveEmptyFolders(_viewModel.Items);
        this.ItemsChanged();
    }

    private void Panel_OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        // Another window took the mouse, such as when the user pressed Alt+Tab.
        if (ReferenceEquals(e.OriginalSource, LauncherPanel))
        {
            this.CancelDrag();
        }
    }

    /// <summary>
    /// Ends the drag and returns the item to where it started.
    /// </summary>
    private void CancelDrag()
    {
        if (_drag is not { } drag)
        {
            return;
        }

        this.EndDrag();
        var parent = this.GetParent(drag.Item);
        if (ReferenceEquals(parent, drag.Origin))
        {
            Move(drag.Item, parent, drag.OriginIndex);
            return;
        }

        parent.Remove(drag.Item);
        drag.Origin.Insert(Math.Min(drag.OriginIndex, drag.Origin.Count), drag.Item);
    }

    private void EndDrag()
    {
        if (_drag is not { } drag)
        {
            return;
        }

        // Releasing the mouse raises LostMouseCapture, which must find no drag to cancel.
        _drag = null;
        _dragTimer.Stop();
        this.SetDropTarget(null);
        drag.Item.IsDragging = false;
        drag.Ghost.Close();
        LauncherPanel.ReleaseMouseCapture();
    }

    private bool IsPointerOverPanel() => IsPointerOver(LauncherPanel, 10);

    private static bool IsPointerOver(FrameworkElement element, double margin)
    {
        var bounds = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
        bounds.Inflate(margin, margin);
        return bounds.Contains(Mouse.GetPosition(element));
    }

    #region Files from other programs

    private void Window_OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;

        if (SheetLayer.IsVisible || _viewModel.IsSearching || !HasItems(e.Data))
        {
            return;
        }

        e.Effects = GetEffect(e);

        var (grid, intent) = this.GetDropIntent(e);
        this.TurnPageAtEdge(grid, e.GetPosition(grid));
        this.SetDropTarget(intent.Action == DropAction.Combine ? (LaunchItem)grid.Items[intent.Index]! : null);
        grid.ShowCaret(intent.Action == DropAction.Insert ? intent.Index : -1);
    }

    private void Window_OnDragLeave(object sender, DragEventArgs e) => this.ClearDropMarks();

    private async void Window_OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        this.ClearDropMarks();

        e.Effects = DragDropEffects.None;

        if (SheetLayer.IsVisible || _viewModel.IsSearching || ReadItems(e.Data) is not { Count: > 0 } items)
        {
            return;
        }

        e.Effects = GetEffect(e);

        var (grid, intent) = this.GetDropIntent(e);
        var isCombining = intent.Action == DropAction.Combine;
        var parent = isCombining ? ((LaunchItem)grid.Items[intent.Index]!).Items : (ObservableCollection<LaunchItem>)grid.ItemsSource;

        // The program the files came from waits until this method returns, so no question can be asked before then.
        await Dispatcher.Yield(DispatcherPriority.Background);
        var added = await this.AddItemsAsync(items, parent, isCombining ? int.MaxValue : intent.Index);

        if (added.Count > 0)
        {
            this.ShowNotice(added.Count == 1 ? $"Added {added[0].Name}" : $"Added {added.Count} items");
        }
    }

    /// <summary>
    /// Returns a link, or a copy when the source offers no link. A move would let the source delete the file.
    /// </summary>
    private static DragDropEffects GetEffect(DragEventArgs e)
    {
        return (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
    }

    private (TileGrid Grid, DropIntent Intent) GetDropIntent(DragEventArgs e)
    {
        var grid = _viewModel.OpenFolder is null ? PinnedGrid : FolderGrid;
        return (grid, grid.GetIntent(e.GetPosition(grid), null, x => x.IsFolder));
    }

    private void ClearDropMarks()
    {
        this.SetDropTarget(null);
        PinnedGrid.ShowCaret(-1);
        FolderGrid.ShowCaret(-1);
        _edge.Restart();
    }

    private static bool HasItems(IDataObject data)
    {
        return data.GetDataPresent(DataFormats.FileDrop)
            || (data.GetDataPresent(DataFormats.UnicodeText) && ShortcutReader.FromAddress(data.GetData(DataFormats.UnicodeText) as string) is not null);
    }

    private static List<LaunchItem> ReadItems(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            return paths.Select(ShortcutReader.FromPath).ToList();
        }

        return ShortcutReader.FromAddress(data.GetData(DataFormats.UnicodeText) as string) is { } item ? [item] : [];
    }

    #endregion
}
