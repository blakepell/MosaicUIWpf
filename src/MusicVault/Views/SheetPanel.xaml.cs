/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MusicVault.Chords;

namespace MusicVault;

/// <summary>
/// The chord sheet library, reader, and editor page.
/// </summary>
public partial class SheetPanel : UserControl
{
    private readonly CatalogStore _store;
    private List<SheetSummary> _library = [];
    private Sheet? _sheet;
    private List<Track> _tracks = [];
    private Sheet? _draft;
    private Track? _target;
    private bool _loading;
    private bool _busy;
    private bool _opened;
    private Task _preferences = Task.CompletedTask;

    private Window Owner => Window.GetWindow(this)!;

    internal event Action? LinksChanged;

    internal SheetPanel(CatalogStore store)
    {
        InitializeComponent();
        _store = store;
        Format.ItemsSource = Enum.GetValues<SheetFormat>();
        Reader.PreferencesChanged += (_, _) =>
        {
            if (_loading || _draft != null || _sheet == null) return;
            _sheet = WithPreferences(_sheet);
            _preferences = PersistAsync(_preferences, _sheet);
        };
    }

    private async Task PersistAsync(Task previous, Sheet sheet)
    {
        try
        {
            await previous;
            await _store.SaveSheetViewAsync(sheet);
        }
        catch (Exception ex) { Report(ex); }
    }

    private void Report(Exception ex) => MessageBox.Show(Owner, ex.Message, "Chord Sheets", MessageBoxButton.OK, MessageBoxImage.Error);

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        Workspace.IsEnabled = false;
        try
        {
            await _preferences;
            await action();
        }
        catch (Exception ex) { Report(ex); }
        finally
        {
            Workspace.IsEnabled = true;
            _busy = false;
        }
    }

    /// <summary>
    /// Loads the library the first time the page is shown. Later visits keep the sheet, draft, and scroll position.
    /// </summary>
    internal Task EnsureOpenedAsync() => _opened ? Task.CompletedTask : OpenAsync(null, null);

    /// <summary>
    /// Moves the keyboard to the sheet search box unless a sheet is being edited.
    /// </summary>
    internal void FocusFilter()
    {
        if (_draft != null) return;
        Library.Visibility = Visibility.Visible;
        // The library may have been collapsed until now, so wait for layout before moving focus.
        _ = Dispatcher.InvokeAsync(() =>
        {
            Filter.Focus();
            Filter.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    internal Task OpenAsync(Track? track, long? id) => RunAsync(async () =>
    {
        if (track == null && _draft != null) return;
        if (!CanDiscard()) return;
        _library = await _store.SheetsAsync();
        _target = track != null && id == null ? track : null;
        Library.Visibility = Visibility.Visible;
        ResetFilter();
        if (_target != null)
        {
            LinkLabel.Text = $"Link selected sheet to “{_target.Title}”";
            await LoadAsync(null);
            if (!string.IsNullOrWhiteSpace(_target.Title) && !string.IsNullOrWhiteSpace(_target.Artist))
                BeginNew("", null);
        }
        else
        {
            await LoadAsync(id ?? _sheet?.Id ?? _library.FirstOrDefault()?.Id);
        }
        _opened = true;
    });

    private async Task LoadAsync(long? id)
    {
        if (id.HasValue)
            (_sheet, _tracks) = await _store.LoadSheetAsync(id.Value);
        else
        {
            _sheet = null;
            _tracks = [];
        }
        ShowSheet();
    }

    private void ShowSheet()
    {
        _draft = null;
        Editor.Visibility = Visibility.Collapsed;
        LibraryButton.IsEnabled = true;
        Actions.Visibility = Visibility.Visible;
        Actions.IsEnabled = _sheet != null;
        Welcome.Visibility = _sheet == null ? Visibility.Visible : Visibility.Collapsed;
        Welcome.Text = _target == null
            ? "Choose a sheet, import a file, or create a new song."
            : $"Choose a sheet to link to “{_target.Title}”, or use New or Import to create one for this recording.";
        Heading.Text = _library.Find(s => s.Id == _sheet?.Id)?.Label ?? "Chord Sheets";
        Reader.Document = _sheet == null ? null : ChordDocument.Parse(_sheet.Source, _sheet.Format);
        SetPreferences(_sheet);
        SyncSelection();
        LinkButton.Visibility = _target == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ResetFilter()
    {
        if (Filter.Text.Length > 0) Filter.Clear();
        else ApplyFilter();
    }

    private void FilterSheets(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        _loading = true;
        var filter = Filter.Text.Trim();
        Sheets.ItemsSource = _library.Where(s => s.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        SyncSelection();
    }

    private void SyncSelection()
    {
        _loading = true;
        var selected = _library.Find(s => s.Id == _sheet?.Id);
        Sheets.SelectedItem = selected != null && Sheets.Items.Contains(selected) ? selected : null;
        if (Sheets.SelectedItem != null) Sheets.ScrollIntoView(Sheets.SelectedItem);
        LinkButton.IsEnabled = Sheets.SelectedItem != null && _tracks.All(t => t.Id != _target?.Id);
        _loading = false;
    }

    private async void SelectSheet(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && Sheets.SelectedItem is SheetSummary item)
            await RunAsync(() => LoadAsync(item.Id));
    }

    private async void EditSheet(object sender, MouseButtonEventArgs e)
    {
        // Ignore double clicks on the scroll bar or empty space.
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source ||
            ItemsControl.ContainerFromElement(Sheets, source) is not ListBoxItem { DataContext: SheetSummary item }) return;
        e.Handled = true;
        await RunAsync(async () =>
        {
            // The first click normally displays the sheet already.
            if (_sheet?.Id != item.Id) await LoadAsync(item.Id);
            if (_sheet != null) BeginEdit(_sheet, _tracks);
        });
    }

    private void ToggleLibrary(object sender, RoutedEventArgs e) =>
        Library.Visibility = Library.IsVisible ? Visibility.Collapsed : Visibility.Visible;

    private void SetPreferences(Sheet? sheet)
    {
        _loading = true;
        Reader.Semitones = sheet?.Semitones ?? 0;
        Reader.UseFlats = sheet?.Flats ?? false;
        Reader.ShowSections = sheet?.Sections ?? true;
        Reader.ShowComments = sheet?.Comments ?? true;
        _loading = false;
    }

    private Sheet WithPreferences(Sheet sheet) => sheet with
    {
        Semitones = Reader.Semitones, Flats = Reader.UseFlats,
        Sections = Reader.ShowSections, Comments = Reader.ShowComments
    };

    private void Smaller(object sender, RoutedEventArgs e) => Reader.FontSize = Math.Max(10, Reader.FontSize - 1);
    private void Larger(object sender, RoutedEventArgs e) => Reader.FontSize = Math.Min(48, Reader.FontSize + 1);

    private void NewSheet(object sender, RoutedEventArgs e) => BeginNew("", null);

    private void BeginNew(string source, string? filename)
    {
        var doc = ChordDocument.Parse(source);
        BeginEdit(new Sheet(0, doc.Title ?? _target?.Title ?? filename ?? "", doc.Artist ?? _target?.Artist ?? "",
            source, SheetFormat.Auto), _target == null ? [] : [_target]);
    }

    private void Edit(object sender, RoutedEventArgs e)
    {
        if (_sheet != null) BeginEdit(_sheet, _tracks);
    }

    private void BeginEdit(Sheet sheet, List<Track> tracks)
    {
        _draft = sheet;
        Library.Visibility = Visibility.Collapsed;
        LibraryButton.IsEnabled = false;
        Actions.Visibility = Welcome.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        LinkExisting.Visibility = sheet.Id == 0 && _target != null && _library.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        Heading.Text = sheet.Id == 0 ? "New sheet" : "Edit sheet";
        _loading = true;
        SongTitle.Text = sheet.Title;
        Artist.Text = sheet.Artist;
        Format.SelectedItem = sheet.Format;
        Source.Text = sheet.Source;
        Linked.Items.Clear();
        foreach (var track in tracks) Linked.Items.Add(track);
        Linked.SelectedIndex = 0;
        Matches.ItemsSource = null;
        TrackQuery.Text = sheet.Title;
        _loading = false;
        SetPreferences(sheet);
        Preview();
        // Opening a recording or importing temporarily disables the workspace.
        if (_busy) _ = Dispatcher.InvokeAsync(() => Source.Focus());
        else Source.Focus();
    }

    private void PreviewChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading && _draft != null) Preview();
    }

    private void Preview()
    {
        var doc = ChordDocument.Parse(Source.Text, (SheetFormat)Format.SelectedItem);
        Reader.Document = doc;
        SourceLabel.Text = $"Source · {doc.Format}";
        if (SongTitle.Text.Length == 0 && doc.Title != null) SongTitle.Text = doc.Title;
        if (Artist.Text.Length == 0 && doc.Artist != null) Artist.Text = doc.Artist;
    }

    private async void Import(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Filter = "Chord sheets|*.txt;*.cho;*.chordpro;*.chopro;*.crd;*.pro|All files|*.*"
        };
        if (picker.ShowDialog(Owner) != true) return;
        await RunAsync(async () => BeginNew(await File.ReadAllTextAsync(picker.FileName),
            Path.GetFileNameWithoutExtension(picker.FileName)));
    }

    private void SearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        FindTracks(sender, e);
    }

    private async void FindTracks(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            var page = await _store.PageAsync(new(CatalogView.AllTracks, TrackQuery.Text.Trim()), 0, 100, default);
            Matches.ItemsSource = page?.Entries;
            Matches.SelectedIndex = 0;
            if (Matches.Items.Count == 0) MessageBox.Show(Owner, "No matching recordings.", "Chord Sheets");
        });
        if (Matches.Items.Count > 0) Matches.IsDropDownOpen = true;
    }

    private void Link(object sender, RoutedEventArgs e)
    {
        if (Matches.SelectedItem is not Track track) return;
        var existing = Linked.Items.Cast<Track>().FirstOrDefault(t => t.Id == track.Id);
        if (existing == null) Linked.Items.Add(track);
        Linked.SelectedItem = existing ?? track;
    }

    private void Unlink(object sender, RoutedEventArgs e)
    {
        if (Linked.SelectedIndex < 0) return;
        Linked.Items.RemoveAt(Linked.SelectedIndex);
        Linked.SelectedIndex = 0;
    }

    private async void LinkCurrent(object sender, RoutedEventArgs e)
    {
        if (_target == null || _sheet == null) return;
        await RunAsync(() => CommitAsync(_sheet, [.. _tracks.Select(t => t.Id), _target.Id]));
    }

    private Sheet GetDraft()
    {
        var source = Source.Text;
        if (source.ReplaceLineEndings() == _draft!.Source.ReplaceLineEndings()) source = _draft.Source;
        return WithPreferences(_draft with
        {
            Title = SongTitle.Text.Trim(), Artist = Artist.Text.Trim(), Source = source,
            Format = (SheetFormat)Format.SelectedItem
        });
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        var draft = GetDraft();
        if (draft.Title.Length == 0 || string.IsNullOrWhiteSpace(draft.Source))
        {
            MessageBox.Show(Owner, "Enter a title and chord sheet text.", "Chord Sheets");
            return;
        }
        await RunAsync(() => CommitAsync(draft, Linked.Items.Cast<Track>().Select(t => t.Id).ToArray()));
    }

    private async Task CommitAsync(Sheet sheet, long[] tracks)
    {
        var id = await _store.SaveSheetAsync(sheet, tracks);
        LinksChanged?.Invoke();
        _target = null;
        _library = await _store.SheetsAsync();
        ResetFilter();
        Library.Visibility = Visibility.Visible;
        await LoadAsync(id);
    }

    private async void Delete(object sender, RoutedEventArgs e)
    {
        if (_sheet == null || MessageBox.Show(Owner, $"Delete “{_sheet.Title}” and its links? Recordings will be kept.",
                "Chord Sheets", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync(async () =>
        {
            await _store.DeleteSheetAsync(_sheet.Id);
            LinksChanged?.Invoke();
            _library.RemoveAll(s => s.Id == _sheet.Id);
            ApplyFilter();
            await LoadAsync((Sheets.Items.Cast<SheetSummary>().FirstOrDefault())?.Id);
        });
    }

    private bool CanDiscard()
    {
        if (_draft == null) return true;
        if (GetDraft() == _draft)
        {
            if (_draft.Id == 0 && _draft.Source.Length == 0 && Linked.Items.Count == (_target == null ? 0 : 1) &&
                (_target == null || Linked.Items.Contains(_target))) return true;
            if (_draft.Id != 0 && Linked.Items.Cast<Track>().Select(t => t.Id).SequenceEqual(_tracks.Select(t => t.Id)))
                return true;
        }
        return MessageBox.Show(Owner, $"Discard the unsaved chord sheet “{SongTitle.Text.Trim()}”?", "Chord Sheets", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void CancelEdit(object sender, RoutedEventArgs e)
    {
        if (!CanDiscard()) return;
        Library.Visibility = Visibility.Visible;
        ShowSheet();
    }

    /// <summary>
    /// Determines whether the application can close now.
    /// </summary>
    /// <param name="retry">Called when pending reader preferences have been saved and closing can continue.</param>
    internal bool PrepareToClose(Action retry)
    {
        if (_busy || !CanDiscard()) return false;
        _draft = null;
        if (_preferences.IsCompleted) return true;
        _ = FinishAsync();
        return false;

        async Task FinishAsync()
        {
            await RunAsync(() => Task.CompletedTask);
            _ = Dispatcher.InvokeAsync(retry);
        }
    }

    private void ShowExport(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }

    private async void Export(object sender, RoutedEventArgs e)
    {
        if (_sheet == null || Reader.Document == null) return;
        var mode = (string)((MenuItem)sender).Tag;
        bool markdown = mode.StartsWith("md");
        string extension = markdown ? "md" : mode == "source" && Reader.Document.Format == SheetFormat.ChordPro ? "cho" : "txt";
        var picker = new SaveFileDialog
        {
            FileName = string.Join("_", _sheet.Title.Split(Path.GetInvalidFileNameChars())),
            Filter = $"{extension.ToUpperInvariant()} files|*.{extension}", DefaultExt = extension
        };
        if (picker.ShowDialog(Owner) != true) return;
        string body = mode == "source" ? _sheet.Source : Reader.Document.Export(markdown,
            mode.EndsWith("original") ? 0 : Reader.Semitones, Reader.UseFlats, Reader.ShowSections, Reader.ShowComments);
        await RunAsync(() => File.WriteAllTextAsync(picker.FileName, body));
    }
}
