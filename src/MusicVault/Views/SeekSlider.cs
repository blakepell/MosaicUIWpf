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
using System.Windows.Input;

namespace MusicVault;

/// <summary>
/// A playback position slider that previews a drag and seeks once when the pointer is released.
/// </summary>
public sealed class SeekSlider : Slider
{
    private long? _trackKey;
    private double _thumbOffset;

    /// <summary>
    /// Gets a value that indicates whether the user is dragging the playback position.
    /// </summary>
    public bool IsSeeking => _trackKey.HasValue;

    private VaultViewModel? Vault => DataContext as VaultViewModel;

    private System.Windows.Controls.Primitives.Track? PositionTrack =>
        Template?.FindName("PART_Track", this) as System.Windows.Controls.Primitives.Track;

    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (Vault?.CurrentQueueItem is not { } item || PositionTrack is not { } track || !CaptureMouse())
        {
            return;
        }

        e.Handled = true;
        Focus();
        _trackKey = item.Key;
        _thumbOffset = track.Thumb.IsMouseOver
            ? e.GetPosition(track.Thumb).X - track.Thumb.ActualWidth / 2
            : 0;
        UpdatePreview(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (IsSeeking)
        {
            e.Handled = true;
            UpdatePreview(e);
        }
    }

    /// <inheritdoc />
    protected override async void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (_trackKey is not { } key || Vault is not { } vault)
        {
            return;
        }

        e.Handled = true;
        UpdatePreview(e);
        var position = Value;
        _trackKey = null;
        ReleaseMouseCapture();
        if (vault.CurrentQueueItem?.Key == key)
        {
            await vault.SeekAsync(position);
        }
        if (!IsSeeking)
        {
            ShowPlaybackPosition();
        }
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (IsSeeking)
        {
            _trackKey = null;
            ShowPlaybackPosition();
        }
    }

    /// <inheritdoc />
    protected override async void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (Vault is not { } vault)
        {
            return;
        }

        var position = e.Key switch
        {
            Key.Left or Key.Down => vault.Elapsed - SmallChange,
            Key.Right or Key.Up => vault.Elapsed + SmallChange,
            Key.PageDown => vault.Elapsed - LargeChange,
            Key.PageUp => vault.Elapsed + LargeChange,
            Key.Home => 0,
            Key.End => Maximum,
            _ => double.NaN
        };
        if (!double.IsNaN(position))
        {
            e.Handled = true;
            if (!IsSeeking)
            {
                await vault.SeekAsync(Math.Clamp(position, 0, vault.Duration));
            }
        }
    }

    private void UpdatePreview(MouseEventArgs e)
    {
        if (_trackKey == Vault?.CurrentQueueItem?.Key && PositionTrack is { } track)
        {
            var distance = e.GetPosition(track).X - track.Thumb.ActualWidth / 2 - _thumbOffset;
            var position = Minimum + track.ValueFromDistance(distance, 0);
            if (double.IsFinite(position))
            {
                SetCurrentValue(ValueProperty, Math.Clamp(position, Minimum, Maximum));
            }
        }
    }

    private void ShowPlaybackPosition() => GetBindingExpression(ValueProperty)?.UpdateTarget();
}
