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
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Mosaic.UI.Wpf.Controls;

namespace MusicVault;

public partial class MainWindow
{
    private const string DragFormat = "MusicVault.LibraryEntries";
    private DragSource? _dragSource;

    private sealed record DragSource(ListBoxItem Row, LibraryEntry Entry, long? PlaylistId, Point Start, bool DeferSelection);
    private sealed record DragEntries(IReadOnlyList<LibraryEntry> Entries, long? PlaylistId);

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        _dragSource = null;
        if (Ancestor<ButtonBase>(e.OriginalSource) is not null ||
            Ancestor<ListBoxItem>(e.OriginalSource) is not { } row)
        {
            return;
        }
        var entry = row.DataContext switch { LibraryEntry item => item, QueueItem queued => queued.Track, _ => null };
        if (entry is not null)
        {
            var isCatalogRow = ReferenceEquals(Ancestor<ListBox>(row), CatalogList);
            var playlistId = isCatalogRow ? _vault.ActivePlaylist?.Id : null;
            // Leave the selection intact until the gesture becomes a drag or a plain click.
            var deferSelection = isCatalogRow && row.IsSelected && CatalogList.SelectedItems.Count > 1 &&
                Keyboard.Modifiers == ModifierKeys.None;
            _dragSource = new(row, entry, playlistId, e.GetPosition(this), deferSelection);
            e.Handled = deferSelection;
        }
    }

    private void FinishClick(object sender, MouseButtonEventArgs e)
    {
        var source = _dragSource;
        _dragSource = null;
        if (source is { DeferSelection: true } && ReferenceEquals(Ancestor<ListBoxItem>(e.OriginalSource), source.Row)
            && Equals(source.Row.DataContext, source.Entry))
        {
            // Let the ListBox perform its normal selection and reset the Shift-selection anchor.
            source.Row.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left)
            {
                RoutedEvent = Mouse.MouseDownEvent
            });
        }
    }

    private void ContinueDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragSource is not { } source)
        {
            _dragSource = null;
            return;
        }
        var position = e.GetPosition(this);
        if (Math.Abs(position.X - source.Start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - source.Start.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }
        _dragSource = null;
        if (source.Row.DataContext is null ||
            !Equals(source.Row.DataContext is QueueItem queued ? queued.Track : source.Row.DataContext, source.Entry))
        {
            return;
        }
        IReadOnlyList<LibraryEntry> entries = [source.Entry];
        if (ReferenceEquals(Ancestor<ListBox>(source.Row), CatalogList) && source.Row.IsSelected
            && CatalogList.SelectedItems.Count > 1)
        {
            var selected = CatalogList.SelectedItems.Cast<LibraryEntry>().ToHashSet();
            entries = CatalogList.Items.Cast<LibraryEntry>().Where(selected.Contains).ToArray();
        }
        var data = new DataObject(DragFormat, new DragEntries(entries, source.PlaylistId));
        DragDrop.DoDragDrop(source.Row, data, DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void PlaylistDragOver(object sender, DragEventArgs e) =>
        SetDropEffect(e, ReadDrag(e) is not null && sender is SideMenuItemControl { MenuItem: PlaylistMenuItem { Tag: Playlist } }
            ? DragDropEffects.Copy : DragDropEffects.None);

    private async void DropOnPlaylist(object sender, DragEventArgs e)
    {
        if (ReadDrag(e) is { } source &&
            sender is SideMenuItemControl { MenuItem: PlaylistMenuItem { Tag: Playlist playlist } })
        {
            SetDropEffect(e, DragDropEffects.Copy);
            await _vault.AddEntriesToPlaylistAsync(playlist, source.Entries);
        }
    }

    private void CollectionDragOver(object sender, DragEventArgs e)
    {
        var source = ReadDrag(e);
        var effect = _vault.ActivePlaylist is { } playlist && source is not null
            ? source.PlaylistId == playlist.Id ? DragDropEffects.Move : DragDropEffects.Copy
            : DragDropEffects.None;
        SetDropEffect(e, effect);
    }

    private async void DropOnCollection(object sender, DragEventArgs e)
    {
        if (ReadDrag(e) is not { } source || _vault.ActivePlaylist is not { } playlist)
        {
            return;
        }

        if (source.PlaylistId == playlist.Id)
        {
            SetDropEffect(e, DragDropEffects.Move);
            if (source.Entries is [Track track] && Ancestor<ListBoxItem>(e.OriginalSource) is { DataContext: Track target } row)
            {
                await _vault.MovePlaylistEntryAsync(track, target, e.GetPosition(row).Y >= row.ActualHeight / 2);
            }
        }
        else
        {
            SetDropEffect(e, DragDropEffects.Copy);
            await _vault.AddEntriesToPlaylistAsync(playlist, source.Entries);
        }
    }

    private void QueueDragOver(object sender, DragEventArgs e) =>
        SetDropEffect(e, ReadDrag(e) is not null ? DragDropEffects.Copy : DragDropEffects.None);

    private async void DropOnQueue(object sender, DragEventArgs e)
    {
        if (ReadDrag(e) is { } source)
        {
            SetDropEffect(e, DragDropEffects.Copy);
            await _vault.AddEntriesToQueueAsync(source.Entries, next: false);
        }
    }

    private static DragEntries? ReadDrag(DragEventArgs e) => e.Data.GetData(DragFormat, false) as DragEntries;

    private static void SetDropEffect(DragEventArgs e, DragDropEffects effect)
    {
        e.Effects = effect;
        e.Handled = true;
    }
}
