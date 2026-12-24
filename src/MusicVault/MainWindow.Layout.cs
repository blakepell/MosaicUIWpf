/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Mosaic.UI.Wpf.Common;

namespace MusicVault;

public partial class MainWindow
{
    private const double NavigationMaximum = 480;
    private const double ContentMinimum = 360;
    private const double SheetMinimum = 600;
    private const double QueueMinimum = 205;
    private const double QueueMaximum = 600;

    private void RestorePaneWidths()
    {
        if (_appSettings.NavigationWidth is double navigation && double.IsFinite(navigation))
        {
            NavigationColumn.Width = new GridLength(Math.Clamp(navigation, NavigationColumn.MinWidth, NavigationMaximum));
        }
        if (_appSettings.QueueWidth is double queue && double.IsFinite(queue))
        {
            QueueColumn.Width = new GridLength(Math.Clamp(queue, QueueMinimum, QueueMaximum));
        }

        UpdatePaneLimits();
    }

    private void PaneLayoutChanged(object sender, RoutedEventArgs e) => UpdatePaneLimits();

    private void UpdatePaneLimits()
    {
        bool queueOpen = _vault.ShowQueue;
        ContentColumn.MinWidth = _vault.IsSheets ? SheetMinimum : ContentMinimum;
        QueueColumn.MinWidth = queueOpen ? QueueMinimum : 0;
        double navigationMinimum = NavigationColumn.MinWidth;
        double paneSpace = Math.Max(navigationMinimum + QueueColumn.MinWidth,
            MainPanes.ActualWidth - ContentColumn.MinWidth - NavigationSplitter.Width - (queueOpen ? QueueSplitter.Width : 0));

        if (!queueOpen)
        {
            NavigationColumn.MaxWidth = Math.Min(NavigationMaximum, paneSpace);
            QueueColumn.MaxWidth = 0;
            return;
        }

        double navigation = NavigationColumn.Width.Value;
        double queue = QueueColumn.Width.Value;
        if (navigation + queue > paneSpace)
        {
            // Share a shortage proportionally while keeping the requested widths for a larger window.
            double extra = paneSpace - navigationMinimum - QueueMinimum;
            double navigationShare = (navigation - navigationMinimum) / (navigation + queue - navigationMinimum - QueueMinimum);
            navigation = navigationMinimum + extra * navigationShare;
            queue = paneSpace - navigation;
        }

        NavigationColumn.MaxWidth = Math.Clamp(paneSpace - queue, navigationMinimum, NavigationMaximum);
        QueueColumn.MaxWidth = Math.Clamp(paneSpace - navigation, QueueMinimum, QueueMaximum);
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        if (HwndSource.FromHwnd(handle)?.CompositionTarget is not { } target)
        {
            return;
        }

        bool maximize = false;
        Win32.RECT bounds;
        if (_appSettings.WindowPlacement is { } saved && saved.Right > saved.Left && saved.Bottom > saved.Top)
        {
            bounds = new Win32.RECT { Left = saved.Left, Top = saved.Top, Right = saved.Right, Bottom = saved.Bottom };
            maximize = saved.IsMaximized;
        }
        else if (!Win32.GetWindowRect(handle, out bounds))
        {
            return;
        }

        // Select the monitor in screen pixels before converting to WPF units. Monitor origins may be negative.
        var monitor = MonitorFromRect(in bounds, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (monitor == IntPtr.Zero || !Win32.GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        var fromDevice = target.TransformFromDevice;
        var workArea = Rect.Transform(ToRect(info.rcWork), fromDevice);
        var requested = Rect.Transform(ToRect(bounds), fromDevice);
        Width = Math.Clamp(requested.Width, MinWidth, Math.Max(MinWidth, workArea.Width));
        Height = Math.Clamp(requested.Height, MinHeight, Math.Max(MinHeight, workArea.Height));
        Left = Math.Clamp(requested.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - Width));
        Top = Math.Clamp(requested.Top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - Height));
        if (maximize)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel)
        {
            return;
        }

        if (_sheetPanel is { } sheets && !sheets.PrepareToClose(Close))
        {
            e.Cancel = true;
            return;
        }
        _appSettings.NavigationWidth = NavigationColumn.Width.Value;
        _appSettings.QueueWidth = QueueColumn.Width.Value;
        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target && RestoreBounds is { IsEmpty: false } restore)
        {
            var bounds = Rect.Transform(restore, target.TransformToDevice);
            _appSettings.WindowPlacement = new WindowPlacement(
                (int)Math.Round(bounds.Left), (int)Math.Round(bounds.Top), (int)Math.Round(bounds.Right), (int)Math.Round(bounds.Bottom),
                WindowState == WindowState.Maximized);
        }
    }

    private static Rect ToRect(Win32.RECT bounds) => new(bounds.Left, bounds.Top,
        (double)bounds.Right - bounds.Left, (double)bounds.Bottom - bounds.Top);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(in Win32.RECT bounds, uint flags);
}
