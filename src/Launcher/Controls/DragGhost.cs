/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows.Interop;

namespace Launcher.Controls;

/// <summary>
/// The icon that follows the pointer while a tile is dragged. It is a window so it can leave the launcher.
/// </summary>
internal sealed class DragGhost : Window
{
    private readonly FrameworkElement _removeLabel;
    private readonly ScaleTransform _scale = new(0.8, 0.8);
    private IntPtr _handle;

    public DragGhost(LaunchItem item, Window owner)
    {
        this.Owner = owner;
        this.WindowStyle = WindowStyle.None;
        this.ResizeMode = ResizeMode.NoResize;
        this.AllowsTransparency = true;
        this.Background = Brushes.Transparent;
        this.ShowActivated = false;
        this.ShowInTaskbar = false;
        this.Topmost = true;
        this.IsHitTestVisible = false;
        this.Focusable = false;
        this.SizeToContent = SizeToContent.WidthAndHeight;
        this.FontFamily = owner.FontFamily;

        var icon = new ContentControl { Content = item, HorizontalAlignment = HorizontalAlignment.Center, Focusable = false };
        icon.SetResourceReference(ContentTemplateProperty, "LaunchIcon");

        var label = new ContentControl { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Hidden };
        label.SetResourceReference(StyleProperty, "RemoveLabel");
        _removeLabel = label;

        this.Content = new StackPanel
        {
            Margin = new Thickness(16),
            RenderTransform = _scale,
            RenderTransformOrigin = new Point(0.5, 0.35),
            Children = { icon, label }
        };
    }

    /// <summary>
    /// Shows or hides the label that says dropping removes the item.
    /// </summary>
    public bool IsRemoving
    {
        set => _removeLabel.Visibility = value ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>
    /// Centers the icon on the pointer.
    /// </summary>
    public void FollowPointer()
    {
        NativeMethods.GetCursorPos(out var pointer);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var iconCenter = 16 + (Application.Current.TryFindResource("TileIconSize") as double? ?? 44) / 2;
        NativeMethods.SetWindowPos(_handle, NativeMethods.HwndTopmost, (int)(pointer.X - this.ActualWidth * scale / 2),
            (int)(pointer.Y - iconCenter * scale), 0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        NativeMethods.AddExtendedStyle(_handle, NativeMethods.WsExTransparent | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Motion.Animate(_scale, ScaleTransform.ScaleXProperty, 1.12, 180);
        Motion.Animate(_scale, ScaleTransform.ScaleYProperty, 1.12, 180);
    }
}
