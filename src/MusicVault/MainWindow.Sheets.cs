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
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Controls.Primitives;

namespace MusicVault;

public sealed class SheetVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [long id, ILookup<long, SheetSummary> links] && links.Contains(id)
            ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public partial class MainWindow
{
    private SheetPanel? _sheetPanel;
    private int _sheetRequest;

    private async void RefreshSheetLinks()
    {
        int request = ++_sheetRequest;
        try
        {
            var links = _vault.IsReady ? await _vault.SheetCatalog.SheetLinksAsync() : null;
            if (request != _sheetRequest) return;
            _vault.SheetLinks = links;
            RefreshSheetShortcut();
        }
        catch (Exception ex) { _vault.Status = $"Could not read chord sheets. {ex.Message}"; }
    }

    private void RefreshSheetShortcut()
    {
        var track = _vault.CurrentTrack;
        SheetShortcut.IsEnabled = track != null && _vault.SheetLinks != null;
        var sheets = track == null ? [] : LinksFor(track);
        GuitarIcon.Source = (ImageSource)FindResource(sheets.Length > 0 ? "SheetIcon" : "UnlinkedSheetIcon");
        SheetShortcut.ToolTip = track == null ? "Chord sheets" : SheetActionLabel(sheets);
        NowPlaying.SetSheetAction(GuitarIcon.Source, (string)SheetShortcut.ToolTip, SheetShortcut.IsEnabled);
    }

    private SheetSummary[] LinksFor(Track track) => _vault.SheetLinks?[track.Id].ToArray() ?? [];

    private static string SheetActionLabel(SheetSummary[] sheets) => sheets.Length switch
    {
        0 => "Create or link a chord sheet…",
        1 => $"Open chord sheet · {sheets[0].Label}",
        _ => $"Open chord sheet ({sheets.Length})"
    };

    private async void OpenSheetLibrary()
    {
        _vault.NavigateSheets();
        // The catalog opens after the window appears. ModelChanged calls this again once it is ready.
        if (_vault.IsReady) await EnsureSheetPanel().EnsureOpenedAsync();
    }

    /// <summary>
    /// Returns the single chord sheet page, which keeps its state while other pages are shown.
    /// </summary>
    private SheetPanel EnsureSheetPanel()
    {
        if (_sheetPanel == null)
        {
            _sheetPanel = new SheetPanel(_vault.SheetCatalog);
            _sheetPanel.LinksChanged += RefreshSheetLinks;
            SheetHost.Child = _sheetPanel;
        }
        return _sheetPanel;
    }

    private void OpenTrackSheets(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var track = button.DataContext as Track ?? _vault.CurrentTrack;
        if (track == null) return;
        var sheets = LinksFor(track);
        if (sheets.Length <= 1)
        {
            ShowSheets(track, sheets.FirstOrDefault()?.Id);
            return;
        }

        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        PopulateSheetChoices(menu, track, sheets);
        menu.IsOpen = true;
    }

    private void AddSheetAction(ContextMenu menu, Track track)
    {
        var sheets = LinksFor(track);
        var item = new MenuItem
        {
            Header = SheetActionLabel(sheets).Replace("_", "__"),
            Icon = new Image { Source = (ImageSource)FindResource("SheetIcon"), Width = 16, Height = 16 },
            IsEnabled = _vault.SheetLinks != null
        };
        if (sheets.Length > 1) PopulateSheetChoices(item, track, sheets);
        else item.Click += (_, _) => ShowSheets(track, sheets.FirstOrDefault()?.Id);
        menu.Items.Add(item);
    }

    private void PopulateSheetChoices(ItemsControl menu, Track track, SheetSummary[] sheets)
    {
        foreach (var sheet in sheets)
        {
            var item = new MenuItem { Header = sheet.Label.Replace("_", "__") };
            item.Click += (_, _) => ShowSheets(track, sheet.Id);
            menu.Items.Add(item);
        }
    }

    private async void ShowSheets(Track? track, long? id)
    {
        _vault.NavigateSheets();
        NowPlaying.Close();
        await EnsureSheetPanel().OpenAsync(track, id);
    }
}
