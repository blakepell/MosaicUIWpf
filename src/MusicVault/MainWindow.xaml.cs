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
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Argus.IO;
using Argus.Memory;
using Microsoft.Win32;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Cache;
using Mosaic.UI.Wpf.Controls;
using Mosaic.UI.Wpf.Controls.Scripting;
using Mosaic.UI.Wpf.Themes;

namespace MusicVault;

/// <summary>
/// The Music Vault library, queue, and transport shell.
/// </summary>
public partial class MainWindow : Window
{
    private readonly VaultViewModel _vault;
    private readonly AppSettings _appSettings;
    private readonly ThemeManager _themeManager;
    private readonly SideMenuItem _music;
    private readonly SideMenuItem _settings;
    private readonly SideMenuItem _database;
    private readonly SideMenuItem _scripting;
    private readonly int _playlistStart;
    private readonly DispatcherTimer _clock;
    private readonly DispatcherTimer _settingsFilterDebounce;
    private long? _seekTrackKey;
    private double _seekThumbOffset;

    public MainWindow()
    {
        InitializeComponent();
        _vault = AppServices.GetRequiredService<VaultViewModel>();
        _appSettings = AppServices.GetRequiredService<AppSettings>();
        var scriptEnvironment = new ScriptEnvironment();
        scriptEnvironment.RegisterModule(new VaultScriptClient(_vault, Dispatcher, DownloadArtworkAsync));
        ScriptEditor.Environment = scriptEnvironment;
        ScriptEditor.ShowSaveDialog = dialog => ShowRememberedDialog(dialog, "SaveScript");
        DatabaseQuery.ShowSaveDialog = dialog => ShowRememberedDialog(dialog, $"SaveDatabaseResults.{dialog.DefaultExt}");
        UpdatePlaylistExportFolderSetting();
        InitializeFileAssociations();
        _themeManager = AppServices.GetRequiredService<ThemeManager>();
        ThemeSelector.SelectedValue = _themeManager.Theme;
        ThemeSelector.SelectionChanged += ThemeSelectionChanged;
        RestorePaneWidths();
        DataContext = _vault;
        _vault.PropertyChanged += ModelChanged;
        _music = new SideMenuItem("Music", command: _vault.NavigateHomeCommand) { ImageSource = ImageCache.GetImage("app.png") };
        _settings = new SideMenuItem("Settings", command: _vault.NavigateSettingsCommand)
        {
            ImageSource = (ImageSource)FindResource("SettingsIcon")
        };
        _database = new SideMenuItem("Database", command: _vault.NavigateDatabaseCommand)
        {
            ImageSource = (ImageSource)FindResource("DatabaseIcon")
        };
        _scripting = new SideMenuItem("Scripting", command: _vault.NavigateScriptingCommand)
        {
            ImageSource = (ImageSource)FindResource("ScriptingIcon")
        };
        var optionsEnd = Navigation.MenuItems.Count - 1;
        Navigation.MenuItems.Insert(optionsEnd, _music);
        Navigation.MenuItems.Insert(optionsEnd + 1, _settings);
        Navigation.MenuItems.Insert(optionsEnd + 2, _database);
        Navigation.MenuItems.Insert(optionsEnd + 3, _scripting);
        Navigation.MenuItems.Insert(optionsEnd + 4, new SideMenuItem("Chord Sheets",
            command: new CommunityToolkit.Mvvm.Input.RelayCommand(OpenSheetLibrary))
        {
            ImageSource = (ImageSource)FindResource("SheetIcon")
        });
        _playlistStart = Navigation.MenuItems.Count;
        _clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _clock.Tick += (_, _) => _vault.Tick(_seekTrackKey.HasValue);
        _settingsFilterDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(275) };
        _settingsFilterDebounce.Tick += (_, _) =>
        {
            _settingsFilterDebounce.Stop();
            ApplySettingsFilter();
        };
        ThemeManager.ThemeChanged += SyncThemeSelection;
    }

    private void SettingsSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        // Restart the debounce window on every keystroke so filtering runs once typing pauses.
        _settingsFilterDebounce.Stop();
        _settingsFilterDebounce.Start();
    }

    /// <summary>
    /// Shows only the <see cref="SettingsItem"/> cards whose title contains the settings search text.
    /// </summary>
    private void ApplySettingsFilter()
    {
        var filter = SettingsSearch.Text.Trim();

        foreach (var item in SettingsPanel.Children.OfType<SettingsItem>())
        {
            var match = filter.Length == 0 || (item.Title?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);
            item.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void CycleTheme(object sender, RoutedEventArgs e) => _themeManager.CycleTheme();

    private void ThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeSelector.SelectedValue is MosaicThemeMode theme && theme != _themeManager.Theme)
        {
            _themeManager.Theme = theme;
            _appSettings.Theme = theme;
        }
    }

    private void SyncThemeSelection(object? sender, MosaicThemeMode theme) => ThemeSelector.SelectedValue = _themeManager.Theme;

    private async void ToggleFavorite(object? sender, EventArgs e)
    {
        if (sender is FavoriteCheckBox { DataContext: Track track } checkbox)
        {
            await _vault.ToggleFavoriteAsync(track);
            checkbox.GetBindingExpression(FavoriteCheckBox.IsCheckedProperty)?.UpdateTarget();
        }
    }

    private void CommitRecentlyPlayedLimit(object sender, RoutedEventArgs e)
    {
        var input = (NumericTextBox)sender;
        if (int.TryParse(input.Text, out var limit) && limit >= 0)
        {
            _vault.RecentlyPlayedLimit = limit;
        }
        input.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
    }

    private void RecentlyPlayedLimitKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitRecentlyPlayedLimit(sender, e);
            e.Handled = true;
        }
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= WindowLoaded;
        Navigation.SelectedItem = _music;
        _clock.Start();
        await _vault.InitializeAsync(_appSettings, AppServices.GetRequiredService<JsonFileService>().FolderPath);
        if (App.CommandLineArguments is { Length: > 0 } paths)
        {
            await _vault.PlayFilesAsync(paths);
        }
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        _editor?.Close(false);
        _clock.Stop();
        ThemeManager.ThemeChanged -= SyncThemeSelection;
        DatabaseQuery.Dispose();
        ScriptEditor.Stop();
        _vault.PropertyChanged -= ModelChanged;
        _vault.SaveQueueOnExit();
        _vault.Dispose();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(VaultViewModel.CurrentTrack):
                RefreshSheetShortcut();
                break;
            case nameof(VaultViewModel.IsReady):
                RefreshSheetLinks();
                break;
            case nameof(VaultViewModel.IsQueueOpen):
                UpdatePaneLimits();
                break;
            case nameof(VaultViewModel.Screen):
            case nameof(VaultViewModel.ActivePlaylist):
                _ = Dispatcher.InvokeAsync(SyncNavigation, DispatcherPriority.DataBind);
                break;
            case nameof(VaultViewModel.Playlists):
                SyncPlaylistMenu();
                break;
            case nameof(VaultViewModel.CurrentQueueItem) when _vault.CurrentQueueItem is { } item:
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (_vault.IsQueueOpen)
                    {
                        QueueList.ScrollIntoView(item);
                    }
                }, DispatcherPriority.Loaded);
                break;
        }
    }

    private void SyncPlaylistMenu()
    {
        var menu = Navigation.MenuItems;
        var playlistItems = menu.OfType<PlaylistMenuItem>().ToDictionary(item => ((Playlist)item.Tag!).Id);
        var sort = _appSettings.PlaylistSort;
        var playlists = _vault.Playlists.OrderByDescending(playlist => sort switch
        {
            PlaylistSortOrder.LastPlayed => playlist.LastPlayed,
            PlaylistSortOrder.MostPlayed => playlist.PlayCount,
            _ => 0L
        }).ThenBy(playlist => playlist.Name, StringComparer.CurrentCultureIgnoreCase);
        var index = _playlistStart;
        foreach (var playlist in playlists)
        {
            if (playlistItems.TryGetValue(playlist.Id, out var item))
            {
                item.Tag = playlist;
                item.Text = playlist.Name;
                if (!ReferenceEquals(menu[index], item))
                {
                    menu.Move(menu.IndexOf(item), index);
                }
            }
            else
            {
                menu.Insert(index, new PlaylistMenuItem
                {
                    Tag = playlist,
                    Text = playlist.Name,
                    IconTemplate = (DataTemplate)Navigation.FindResource("PlaylistNavigationIcon")
                });
            }
            index++;
        }
        while (menu.Count > index)
        {
            menu.RemoveAt(index);
        }
    }

    private void SyncNavigation()
    {
        Navigation.SelectedItem = _vault.Screen switch
        {
            VaultScreen.Settings => _settings,
            VaultScreen.Database => _database,
            VaultScreen.Scripting => _scripting,
            VaultScreen.Playlist when _vault.ActivePlaylist is { } active =>
                Navigation.MenuItems.FirstOrDefault(item => item.Tag is Playlist playlist && playlist.Id == active.Id),
            _ => _music
        };
    }

    private async void OpenPlaylistFromMenu(object? sender, SideMenuItemClickEventArgs e)
    {
        if (e.Item is PlaylistMenuItem { Tag: Playlist playlist } && playlist.Id != _vault.ActivePlaylist?.Id)
        {
            await _vault.OpenPlaylistCommand.ExecuteAsync(playlist);
        }
    }

    private async void PlayPlaylistFromMenu(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && sender is SideMenuItemControl { MenuItem.Tag: Playlist playlist })
        {
            e.Handled = true;
            await _vault.PlayPlaylistCommand.ExecuteAsync(playlist);
        }
    }

    private void ActivatePlaylistFromKeyboard(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && sender is SideMenuItemControl { MenuItem: { } item })
        {
            e.Handled = true;
            Navigation.SelectItem(item);
        }
    }

    private void OpenSettings(object sender, RoutedEventArgs e) => Navigation.SelectItem(_settings);

    private void OpenSettingsFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = AppServices.GetRequiredService<JsonFileService>().FolderPath;
            using var process = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            _vault.Status = $"Could not open the settings folder. {ex.Message}";
        }
    }

    private async void BackupAsync(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.SetCurrentValue(IsEnabledProperty, false);
        var toasts = ToastManager.ForElement(this);
        toasts?.Show("Backup started", "Creating a backup of your settings and catalog.", ToastSeverity.Info, TimeSpan.FromSeconds(4));
        try
        {
            var settingsFolder = AppServices.GetRequiredService<JsonFileService>().FolderPath;
            var archiveName = await _vault.CreateBackupAsync(settingsFolder);
            toasts?.Show("Backup complete", $"Saved {archiveName} in the Backup folder.", ToastSeverity.Success, TimeSpan.FromSeconds(6));
        }
        catch (OperationCanceledException)
        {
            // The window is closing.
        }
        catch (Exception ex)
        {
            Trace.TraceError("Music Vault backup failed: {0}", ex);
            toasts?.Show("Backup failed", ex.Message, ToastSeverity.Error, TimeSpan.FromSeconds(8));
        }
        finally
        {
            button.SetCurrentValue(IsEnabledProperty, _vault.IsReady);
        }
    }

    private async void AddFolder(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Choose a folder to index" };
        if (ShowRememberedDialog(picker, "AddMusicFolder"))
        {
            await _vault.AddFolderAsync(picker.FolderName);
        }
    }

    private void InitializeFileAssociations()
    {
        AudioFileTypes.ItemsSource = AudioFiles.SupportedExtensions.Order(StringComparer.Ordinal).ToArray();
        var elevated = FileAssociations.IsElevated();
        RegisterFileTypesButton.IsEnabled = elevated;
        FileAssociationsSetting.Description = elevated
            ? "Select the formats Music Vault offers in Windows Default apps."
            : "Run Music Vault as administrator to register audio formats.";

        try
        {
            foreach (var extension in FileAssociations.ReadRegisteredExtensions())
            {
                AudioFileTypes.SelectedItems.Add(extension);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _vault.Status = $"Could not read Windows file associations. {ex.Message}";
        }
    }

    private void RegisterFileTypes(object sender, RoutedEventArgs e)
    {
        var extensions = AudioFileTypes.SelectedItems.Cast<string>().ToArray();
        try
        {
            FileAssociations.Register(extensions);
            _vault.Status = extensions.Length == 0
                ? "Removed Music Vault’s file type registrations. You can change existing defaults in Default apps."
                : "Registered the selected formats. Choose Music Vault in Default apps to open them from Explorer.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _vault.Status = $"Could not register Windows file associations. {ex.Message}";
        }
    }

    private void OpenDefaultApps(object sender, RoutedEventArgs e)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(FileAssociations.DefaultAppsUri) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            _vault.Status = $"Could not open Windows Default apps. {ex.Message}";
        }
    }

    private async void RemoveFolder(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MusicFolder folder)
        {
            await _vault.RemoveFolderAsync(folder);
        }
    }

    private async void ImportPlaylist(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Import playlists",
            Filter = "M3U playlists (*.m3u;*.m3u8)|*.m3u;*.m3u8",
            Multiselect = true
        };
        if (ShowRememberedDialog(picker, "ImportPlaylists"))
        {
            await _vault.ImportPlaylistsAsync(picker.FileNames);
        }
    }

    private void BrowsePlaylistExportFolder(object sender, RoutedEventArgs e) =>
        ChoosePlaylistExportFolder("Choose the playlists folder");

    private void PlaylistOptionsOpened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        var selected = Enum.IsDefined(_appSettings.PlaylistSort) ? _appSettings.PlaylistSort : PlaylistSortOrder.Alphabetical;
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is PlaylistSortOrder order)
            {
                item.IsChecked = order == selected;
            }
        }
    }

    private void SortPlaylists(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: PlaylistSortOrder order } && _appSettings.PlaylistSort != order)
        {
            _appSettings.PlaylistSort = order;
            SyncPlaylistMenu();
            App.SaveAppSettings();
        }
    }

    private async void SavePlaylistsToM3u(object sender, RoutedEventArgs e)
    {
        var item = (MenuItem)sender;
        item.IsEnabled = false;
        try
        {
            await _vault.SavePlaylistsToM3uAsync(() => ChoosePlaylistExportFolder("Choose a folder for new M3U playlists"));
        }
        finally
        {
            item.IsEnabled = true;
        }
    }

    private async void ExportAllPlaylists(object sender, RoutedEventArgs e)
    {
        var folder = _appSettings.PlaylistExportFolder;
        if (!Directory.Exists(folder))
        {
            folder = ChoosePlaylistExportFolder("Choose a folder before exporting playlists");
        }
        if (folder is not null)
        {
            await _vault.ExportAllPlaylistsAsync(folder);
        }
    }

    private string? ChoosePlaylistExportFolder(string title)
    {
        var picker = new OpenFolderDialog { Title = title };
        if (CanBrowseFolder(_appSettings.PlaylistExportFolder))
        {
            picker.InitialDirectory = _appSettings.PlaylistExportFolder;
        }
        if (picker.ShowDialog(this) != true)
        {
            return null;
        }

        _appSettings.PlaylistExportFolder = picker.FolderName;
        UpdatePlaylistExportFolderSetting();
        App.SaveAppSettings();
        return picker.FolderName;
    }

    private bool ShowRememberedDialog(CommonItemDialog dialog, string settingsKey)
    {
        var folders = _appSettings.DialogFolders ??= new();
        if (folders.TryGetValue(settingsKey, out var previousFolder) && CanBrowseFolder(previousFolder))
        {
            dialog.InitialDirectory = previousFolder;
        }

        if (dialog.ShowDialog(this) != true)
        {
            return false;
        }

        var selectedFolder = dialog is OpenFolderDialog picker
            ? picker.FolderName
            : Path.GetDirectoryName(((FileDialog)dialog).FileName);
        if (!string.IsNullOrEmpty(selectedFolder) && selectedFolder != previousFolder)
        {
            folders[settingsKey] = selectedFolder;
            App.SaveAppSettings();
        }
        return true;
    }

    private static bool CanBrowseFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
        {
            return false;
        }

        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator();
            entries.MoveNext();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private void UpdatePlaylistExportFolderSetting() =>
        PlaylistExportFolderSetting.Description = _appSettings.PlaylistExportFolder
            ?? "Choose where Music Vault saves new and exported M3U files.";

    private async void ActivateEntry(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || Ancestor<ButtonBase>(e.OriginalSource) is not null
            || Ancestor<ListBoxItem>(e.OriginalSource) is not { } row)
        {
            return;
        }
        e.Handled = true;
        await ActivateAsync(row.DataContext);
    }

    private Task ActivateAsync(object? entry) => entry switch
    {
        Album album => _vault.OpenAlbumCommand.ExecuteAsync(album),
        Track track => _vault.PlayEntryCommand.ExecuteAsync(track),
        QueueItem item => _vault.PlayQueueItemCommand.ExecuteAsync(item),
        _ => Task.CompletedTask
    };

    private async void HandleKey(object sender, KeyEventArgs e)
    {
        if (_editor?.Content is ArtworkPicker or TrackPropertiesPanel)
        {
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.D1 or Key.D2 or Key.D3 && _editor is null)
        {
            Navigation.SelectItem(e.Key switch { Key.D1 => _music, Key.D2 => _settings, _ => _database });
            e.Handled = true;
            return;
        }
        var isToolFocused = DatabaseQuery.IsKeyboardFocusWithin || ScriptEditor.IsKeyboardFocusWithin;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F && !isToolFocused)
        {
            if (!_vault.ShowSearch)
            {
                Navigation.SelectItem(_music);
            }
            GlobalSearch.Focus();
            GlobalSearch.SelectAll();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && !e.IsRepeat
            && QueueList.IsKeyboardFocusWithin && QueueList.SelectedItem is QueueItem selectedItem
            && _vault.RemoveFromQueueCommand.CanExecute(selectedItem))
        {
            e.Handled = true;
            await _vault.RemoveFromQueueCommand.ExecuteAsync(selectedItem);
            return;
        }
        if (e.Key == Key.Enter && Ancestor<ListBoxItem>(e.OriginalSource)?.DataContext is LibraryEntry or QueueItem
            && Ancestor<ButtonBase>(e.OriginalSource) is null)
        {
            e.Handled = true;
            await ActivateAsync(Ancestor<ListBoxItem>(e.OriginalSource)!.DataContext);
            return;
        }
        if (e.Key == Key.MediaPlayPause || (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None
            && !isToolFocused
            && !AudioFileTypes.IsKeyboardFocusWithin
            && Ancestor<TextBoxBase>(e.OriginalSource) is null && Ancestor<ButtonBase>(e.OriginalSource) is null
            && Ancestor<SideMenuItemControl>(e.OriginalSource)?.MenuItem is not PlaylistMenuItem
            && Ancestor<Slider>(e.OriginalSource) is null && !e.IsRepeat))
        {
            e.Handled = true;
            await _vault.TogglePlayCommand.ExecuteAsync(null);
        }
        else if (e.Key == Key.MediaNextTrack)
        {
            e.Handled = true;
            await _vault.NextCommand.ExecuteAsync(null);
        }
        else if (e.Key == Key.MediaPreviousTrack)
        {
            e.Handled = true;
            await _vault.PreviousCommand.ExecuteAsync(null);
        }
    }

    private void BeginSeek(object sender, MouseButtonEventArgs e)
    {
        if (_vault.CurrentQueueItem is not { } item ||
            SeekSlider.Template.FindName("PART_Track", SeekSlider) is not System.Windows.Controls.Primitives.Track track ||
            !SeekSlider.CaptureMouse())
        {
            return;
        }

        e.Handled = true;
        SeekSlider.Focus();
        _seekTrackKey = item.Key;
        _seekThumbOffset = track.Thumb.IsMouseOver
            ? e.GetPosition(track.Thumb).X - track.Thumb.ActualWidth / 2
            : 0;
        UpdateSeekPreview(e);
    }

    private void PreviewSeek(object sender, MouseEventArgs e)
    {
        if (_seekTrackKey.HasValue)
        {
            e.Handled = true;
            UpdateSeekPreview(e);
        }
    }

    private void UpdateSeekPreview(MouseEventArgs e)
    {
        if (_seekTrackKey == _vault.CurrentQueueItem?.Key &&
            SeekSlider.Template.FindName("PART_Track", SeekSlider) is System.Windows.Controls.Primitives.Track track)
        {
            var distance = e.GetPosition(track).X - track.Thumb.ActualWidth / 2 - _seekThumbOffset;
            var position = SeekSlider.Minimum + track.ValueFromDistance(distance, 0);
            if (double.IsFinite(position))
            {
                SeekSlider.SetCurrentValue(Slider.ValueProperty, Math.Clamp(position, SeekSlider.Minimum, SeekSlider.Maximum));
            }
        }
    }

    private async void EndSeek(object sender, MouseButtonEventArgs e)
    {
        if (_seekTrackKey is not { } key)
        {
            return;
        }

        e.Handled = true;
        UpdateSeekPreview(e);
        var position = SeekSlider.Value;
        _seekTrackKey = null;
        SeekSlider.ReleaseMouseCapture();
        if (_vault.CurrentQueueItem?.Key == key)
        {
            await _vault.SeekAsync(position);
        }
        if (!_seekTrackKey.HasValue)
        {
            SeekSlider.GetBindingExpression(Slider.ValueProperty)?.UpdateTarget();
        }
    }

    private void CancelSeek(object sender, MouseEventArgs e)
    {
        if (_seekTrackKey.HasValue)
        {
            _seekTrackKey = null;
            SeekSlider.GetBindingExpression(Slider.ValueProperty)?.UpdateTarget();
        }
    }

    private async void KeyboardSeek(object sender, KeyEventArgs e)
    {
        var position = e.Key switch
        {
            Key.Left or Key.Down => _vault.Elapsed - SeekSlider.SmallChange,
            Key.Right or Key.Up => _vault.Elapsed + SeekSlider.SmallChange,
            Key.PageDown => _vault.Elapsed - SeekSlider.LargeChange,
            Key.PageUp => _vault.Elapsed + SeekSlider.LargeChange,
            Key.Home => 0,
            Key.End => SeekSlider.Maximum,
            _ => double.NaN
        };
        if (!double.IsNaN(position))
        {
            e.Handled = true;
            if (!_seekTrackKey.HasValue)
            {
                await _vault.SeekAsync(Math.Clamp(position, 0, _vault.Duration));
            }
        }
    }

    private static T? Ancestor<T>(object? source) where T : DependencyObject
    {
        for (var current = source as DependencyObject; current is not null;)
        {
            if (current is T result)
            {
                return result;
            }
            current = current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) :
                current is FrameworkContentElement text ? text.Parent : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}

/// <summary>
/// A SideMenu item rendered with playlist artwork and playlist interactions.
/// </summary>
public sealed class PlaylistMenuItem : SideMenuItem;

/// <summary>
/// Shows an empty-state element when its item count is zero.
/// </summary>
public sealed class EmptyCountVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>
/// Inverts a Boolean view property.
/// </summary>
public sealed class InvertBoolean : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is false;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
