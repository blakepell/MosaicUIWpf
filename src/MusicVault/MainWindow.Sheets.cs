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
using System.Windows.Shapes;
using Mosaic.UI.Wpf.Themes;

namespace MusicVault;

public partial class MainWindow
{
    private SheetWindow? _sheetWindow;
    private int _sheetRequest;
    private List<SheetSummary> _linkedSheets = [];

    private async void RefreshSheetShortcut()
    {
        int request = ++_sheetRequest;
        SheetShortcut.IsEnabled = false;
        GuitarIcon.SetResourceReference(Shape.FillProperty, MosaicTheme.ControlTextSecondaryForegroundBrush);
        SheetShortcut.ToolTip = "Chord sheets";
        if (!_vault.IsReady || _vault.CurrentTrack is not { } track) return;
        try
        {
            var links = await _vault.SheetCatalog.SheetsAsync(track.Id);
            if (request != _sheetRequest) return;
            _linkedSheets = links;
            SheetShortcut.IsEnabled = true;
            SheetShortcut.ToolTip = links.Count == 0 ? "Create or link a chord sheet" : "Open chord sheet";
            if (links.Count > 0) GuitarIcon.SetResourceReference(Shape.FillProperty, MosaicTheme.AccentBrush);
        }
        catch (Exception ex) { _vault.Status = $"Could not read chord sheets. {ex.Message}"; }
    }

    private void OpenSheetLibrary()
    {
        Dispatcher.InvokeAsync(SyncNavigation);
        if (_vault.IsReady) ShowSheets(null, null);
    }

    private void OpenTrackSheets(object sender, RoutedEventArgs e)
    {
        if (_vault.CurrentTrack is not { } track) return;
        if (_linkedSheets.Count <= 1)
        {
            ShowSheets(track, _linkedSheets.FirstOrDefault()?.Id);
            return;
        }

        var menu = new ContextMenu { PlacementTarget = SheetShortcut };
        foreach (var sheet in _linkedSheets)
        {
            var item = new MenuItem { Header = sheet.Label };
            item.Click += (_, _) => ShowSheets(track, sheet.Id);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async void ShowSheets(Track? track, long? id)
    {
        if (_sheetWindow == null)
        {
            _sheetWindow = new SheetWindow(_vault.SheetCatalog) { Owner = this };
            _sheetWindow.LinksChanged += RefreshSheetShortcut;
            _sheetWindow.Closed += (_, _) => _sheetWindow = null;
            _sheetWindow.Show();
        }
        if (_sheetWindow.WindowState == WindowState.Minimized) _sheetWindow.WindowState = WindowState.Normal;
        _sheetWindow.Activate();
        await _sheetWindow.OpenAsync(track, id);
    }
}
