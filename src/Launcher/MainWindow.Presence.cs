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
using System.Windows.Interop;
using Launcher.Controls;

namespace Launcher;

/// <summary>
/// Opens, closes, and places the launcher.
/// </summary>
public partial class MainWindow
{
    // Everything around the tiles: the search row, the heading, the page bubbles, and the bar at the bottom.
    private const double PanelPadding = 48, PanelChrome = 78 + 44 + 2 + 28 + 8 + 56;
    private const int MaxFolderRows = 3;
    private const double MinPanelWidth = 568, MinPanelHeight = 540;

    private WorkArea _workArea;
    private bool _isOpen;
    private bool _isPointerOnTray;
    private long _closedByTrayPress;
    private long _taskbarFocused;
    private bool _wasTaskbarMenuOpen;

    /// <summary>
    /// Opens the launcher on the monitor with the mouse pointer and gives it the keyboard focus.
    /// </summary>
    public async void OpenLauncher()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (_isOpen)
        {
            WindowsIntegration.BringToFront(handle);
            return;
        }

        _isOpen = true;
        var wasVisible = this.IsVisible;
        _workArea = WindowsIntegration.GetCurrentWorkArea();
        this.PlaceWindow();

        if (!wasVisible)
        {
            // The first frame is drawn before the animation starts, so slow first-time work does not skip part of it.
            Motion.Set(Stage, OpacityProperty, 0);
            this.Show();

            // Moving to a monitor with another scale resizes the window, and that finishes only once it is visible.
            this.PlaceWindow();
        }

        WindowsIntegration.BringToFront(handle);
        this.Activate();
        SearchInput.Focus();

        if (!wasVisible)
        {
            await this.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        }

        if (_isOpen)
        {
            this.AnimateOpen(wasVisible);
        }
    }

    /// <summary>
    /// Closes the launcher, which keeps running in the tray.
    /// </summary>
    public void CloseLauncher()
    {
        if (!_isOpen)
        {
            return;
        }

        this.CancelDrag();
        _taskbarTimer.Stop();
        _isOpen = false;

        // The border around the focused tile is drawn above the panel, so it would stay in place while the panel moves.
        Keyboard.ClearFocus();

        // Animating a bitmap is smoother than drawing the shadow and every tile again for each frame.
        Stage.CacheMode = new BitmapCache(_workArea.Scale);

        switch (this.Settings.Animation)
        {
            case LauncherAnimation.Slide:
                Motion.Animate(StageOffset, TranslateTransform.YProperty, this.SlideDistance, 200, true, this.FinishClosing);
                if (this.Settings.Position == LauncherPosition.Center)
                {
                    Motion.Animate(Stage, OpacityProperty, 0, 180, true);
                }

                break;
            case LauncherAnimation.Fade:
                Motion.Animate(Stage, OpacityProperty, 0, 160, true, this.FinishClosing);
                break;
            default:
                this.FinishClosing();
                break;
        }
    }

    /// <summary>
    /// Gets a value that indicates whether a dialog is open. One that belongs to the launcher would disappear with it while
    /// still waiting for an answer, and one that a script shows also keeps the launcher from accepting input.
    /// </summary>
    private bool IsShowingDialog => _dialogCount > 0 || ComponentDispatcher.IsThreadModal;

    private void ToggleLauncher()
    {
        if (this.IsShowingDialog)
        {
            return;
        }

        // With a panel open, the user can come back from another program to finish what they were entering.
        var isReturning = SheetLayer.IsVisible && !this.IsActive;
        if (_isOpen && !isReturning)
        {
            this.CloseLauncher();
        }
        else
        {
            this.OpenLauncher();
        }
    }

    private void ToggleFromTray()
    {
        // Pressing the mouse button on the tray already took the focus and closed the launcher.
        if (Environment.TickCount64 - _closedByTrayPress > 700)
        {
            this.ToggleLauncher();
        }

        _closedByTrayPress = 0;
    }

    /// <summary>
    /// Gets how far the panel slides. In the middle of the screen it has no edge to hide behind, so it moves less and fades.
    /// </summary>
    private double SlideDistance => this.Settings.Position == LauncherPosition.Center ? 60 : this.Height;

    private void AnimateOpen(bool isReversing)
    {
        var animation = this.Settings.Animation;
        var fades = animation == LauncherAnimation.Fade || (animation == LauncherAnimation.Slide && this.Settings.Position == LauncherPosition.Center);
        Stage.CacheMode = animation == LauncherAnimation.None ? null : new BitmapCache(_workArea.Scale);

        if (!isReversing)
        {
            Motion.Set(StageOffset, TranslateTransform.YProperty, animation == LauncherAnimation.Slide ? this.SlideDistance : 0);
        }

        // Text is drawn directly once the panel stops, which is sharper than the bitmap.
        Action settle = () =>
        {
            if (_isOpen)
            {
                Stage.CacheMode = null;
            }
        };

        Motion.Animate(StageOffset, TranslateTransform.YProperty, 0, animation == LauncherAnimation.Slide ? 340 : 0, false,
            animation == LauncherAnimation.Slide ? settle : null);
        Motion.Animate(Stage, OpacityProperty, 1, fades ? 200 : 0, false, animation == LauncherAnimation.Slide ? null : settle);
    }

    private void FinishClosing()
    {
        // The user can open the launcher again before the animation ends.
        if (_isOpen)
        {
            return;
        }

        this.Hide();
        Stage.CacheMode = null;
        _viewModel.IsPinned = false;
        _viewModel.SearchText = "";
        _viewModel.OpenFolder = null;
        FolderLayer.Visibility = Visibility.Collapsed;
        FolderGrid.ItemsSource = null;
        SheetLayer.Visibility = Visibility.Collapsed;
        SheetContent.Content = null;
        _noticeTimer.Stop();
        Notice.Visibility = Visibility.Collapsed;
        PinnedGrid.JumpToPage(0);
    }

    /// <summary>
    /// Gets a value that indicates whether the launcher stays open without the focus. Closing it would discard what the
    /// user entered in a panel, such as an item's properties, and they can be copying that from another program.
    /// </summary>
    private bool StaysOpen => _viewModel.IsPinned || _dialogCount > 0 || SheetLayer.IsVisible;

    private void Window_OnDeactivated(object? sender, EventArgs e)
    {
        if (!_isOpen || this.StaysOpen)
        {
            return;
        }

        if (_isPointerOnTray)
        {
            _closedByTrayPress = Environment.TickCount64;
        }
        else if (this.Settings.ShowInTaskbar && !WindowsIntegration.IsPrimaryButtonDown
                 && WindowsIntegration.GetFocusedShellPart() == ShellPart.Taskbar)
        {
            // The user can be opening the menu of the launcher's taskbar button, which would disappear with the launcher.
            // A left click, such as on the clock, takes the focus before the button is released. A right click does not.
            _taskbarFocused = Environment.TickCount64;
            _wasTaskbarMenuOpen = false;
            _taskbarTimer.Start();
            return;
        }

        this.CloseLauncher();
    }

    /// <summary>
    /// Closes the launcher once the focus leaves the taskbar and its menu, or when no menu opens.
    /// </summary>
    private void WatchTaskbar()
    {
        if (!_isOpen || this.IsActive || this.StaysOpen)
        {
            _taskbarTimer.Stop();
            return;
        }

        const int menuDelay = 1000;
        switch (WindowsIntegration.GetFocusedShellPart())
        {
            case ShellPart.TaskbarMenu:
                _wasTaskbarMenuOpen = true;
                break;
            case ShellPart.Taskbar when _wasTaskbarMenuOpen || Environment.TickCount64 - _taskbarFocused < menuDelay:
            case ShellPart.Changing:
                break;
            default:
                this.CloseLauncher();
                break;
        }
    }

    private void Window_OnClosing(object? sender, CancelEventArgs e)
    {
        // Alt+F4 closes the launcher but leaves it in the tray. Exiting disposes the window first or ignores this.
        if (!_isDisposed && !Application.Current.Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            this.CloseLauncher();
        }
    }

    /// <summary>
    /// The height of one line of a tile's name, which matches the line height in the tile's style.
    /// </summary>
    private const double NameLineHeight = 16;

    /// <summary>
    /// Returns the icon size and the size of a tile, including the gap around it.
    /// </summary>
    private (double Icon, double Width, double Height) GetTileMetrics()
    {
        var (icon, width) = this.Settings.TileSize switch
        {
            TileSize.Small => (32.0, 88.0),
            TileSize.Large => (58.0, 122.0),
            _ => (44.0, 104.0)
        };
        return (icon, width, icon + (this.Settings.ShowLabels ? 40 + this.Settings.NameLines * NameLineHeight : 36));
    }

    /// <summary>
    /// Sizes the window for its tiles and moves it to the chosen part of the work area.
    /// </summary>
    private void PlaceWindow()
    {
        if (_workArea.Scale == 0)
        {
            return;
        }

        var margin = Stage.Margin;
        double availableWidth = (_workArea.Right - _workArea.Left) / _workArea.Scale - margin.Left - margin.Right;
        double availableHeight = (_workArea.Bottom - _workArea.Top) / _workArea.Scale - margin.Top - margin.Bottom;
        var (_, tileWidth, tileHeight) = this.GetTileMetrics();

        // The user's numbers are kept, but a small screen shows fewer tiles at once.
        PinnedGrid.TileHeight = FolderGrid.TileHeight = tileHeight;
        PinnedGrid.Columns = Math.Clamp((int)((availableWidth - PanelPadding) / tileWidth), 1, this.Settings.Columns);
        PinnedGrid.Rows = Math.Clamp((int)((availableHeight - PanelChrome) / tileHeight), 1, this.Settings.Rows);
        FolderGrid.Rows = Math.Min(MaxFolderRows, PinnedGrid.Rows);
        FolderGrid.Width = FolderGrid.Columns * tileWidth;

        var width = Math.Min(availableWidth, Math.Max(MinPanelWidth, PinnedGrid.Columns * tileWidth + PanelPadding)) + margin.Left + margin.Right;
        var height = Math.Min(availableHeight, Math.Max(MinPanelHeight, PinnedGrid.Rows * tileHeight + PanelChrome)) + margin.Top + margin.Bottom;
        int pixelWidth = (int)Math.Round(width * _workArea.Scale), pixelHeight = (int)Math.Round(height * _workArea.Scale);

        var left = this.Settings.Position == LauncherPosition.BottomLeft
            ? _workArea.Left
            : _workArea.Left + (_workArea.Right - _workArea.Left - pixelWidth) / 2;
        var top = this.Settings.Position == LauncherPosition.Center
            ? _workArea.Top + (_workArea.Bottom - _workArea.Top - pixelHeight) / 2
            : _workArea.Bottom - pixelHeight;

        var handle = new WindowInteropHelper(this).Handle;
        for (int pass = 0; pass < 2; pass++)
        {
            // The first call can change the window's scale, and WPF answers that by resizing the window itself.
            NativeMethods.SetWindowPos(handle, NativeMethods.HwndTopmost, left, top, pixelWidth, pixelHeight, NativeMethods.SwpNoActivate);
        }
    }
}
