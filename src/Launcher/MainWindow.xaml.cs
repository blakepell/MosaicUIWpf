/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Argus.Memory;
using Launcher.Controls;
using Launcher.Views;
using Microsoft.Win32;
using Mosaic.UI.Wpf.Controls;
using Mosaic.UI.Wpf.Themes;
using MessageBox = Mosaic.UI.Wpf.Controls.MessageBox;

namespace Launcher;

/// <summary>
/// The launcher's window. It is created once and hidden, not closed, when the user is done with it.
/// </summary>
public partial class MainWindow : Window, IDisposable
{
    private const string IconGlyphFont = "IconFont";

    private readonly LauncherViewModel _viewModel = AppServices.GetRequiredService<LauncherViewModel>();
    private readonly ScriptHost _scripts = AppServices.GetRequiredService<ScriptHost>();
    private readonly ThemeManager _themes = AppServices.GetRequiredService<ThemeManager>();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _wallpaperTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private readonly DispatcherTimer _taskbarTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly TrayIcon _tray;

    private HotKeyListener? _hotKeyListener;
    private HashSet<HotKey> _hotKeys = [];
    private (string, DateTime) _wallpaper;
    private Action? _noticeAction;
    private int _dialogCount;
    private bool _isAdding;
    private bool _isDisposed;

    private AppSettings Settings => _viewModel.Settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainWindow"/> class and adds the launcher to the tray.
    /// </summary>
    public MainWindow()
    {
        this.DataContext = _viewModel;
        this.InitializeComponent();

        new WindowInteropHelper(this).EnsureHandle();
        this.ApplyTaskbarButton();

        _tray = this.CreateTrayIcon();
        _saveTimer.Tick += (_, _) => this.SaveNow();
        _wallpaperTimer.Tick += (_, _) => this.RefreshWallpaper();
        _noticeTimer.Tick += (_, _) => this.HideNotice();
        _taskbarTimer.Tick += (_, _) => this.WatchTaskbar();
        _viewModel.PropertyChanged += this.ViewModel_OnPropertyChanged;
        this.Settings.PropertyChanged += this.Settings_OnPropertyChanged;
        SystemEvents.UserPreferenceChanged += this.SystemEvents_OnUserPreferenceChanged;

        _wallpaper = WindowsIntegration.GetWallpaperStamp();
        this.ApplyTileSize();
        this.ApplyCards();
        this.ApplyBackdrop();
        this.ApplyHotKeys();
    }

    /// <summary>
    /// Removes the launcher from the tray and stops listening for hot keys.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        SystemEvents.UserPreferenceChanged -= this.SystemEvents_OnUserPreferenceChanged;
        _hotKeyListener?.Dispose();
        _tray.Dispose();
    }

    #region Tray and settings

    private TrayIcon CreateTrayIcon()
    {
        var menu = new ContextMenu();
        menu.Items.Add(this.CreateMenuItem("Open launcher", "\uE80F", this.OpenLauncher));
        menu.Items.Add(this.CreateMenuItem("Settings", "\uE713", () =>
        {
            this.OpenLauncher();
            this.ShowSettings();
        }));
        menu.Items.Add(new Separator());
        menu.Items.Add(this.CreateMenuItem("Exit", "\uE7E8", () =>
        {
            if (CloseScriptEditors())
            {
                Application.Current.Shutdown();
            }
        }));

        var tray = new TrayIcon
        {
            Icon = new BitmapImage(new Uri("pack://application:,,,/Launcher;component/Assets/dashboard-48.png")),
            ToolTipText = "Mosaic Launcher",
            ContextMenu = menu
        };
        tray.MouseEnter += (_, _) => _isPointerOnTray = true;
        tray.MouseLeave += (_, _) => _isPointerOnTray = false;
        tray.LeftClick += (_, _) => this.ToggleFromTray();
        tray.Show();
        return tray;
    }

    private void Settings_OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.TileSize) or nameof(AppSettings.ShowLabels) or nameof(AppSettings.NameLines):
                this.ApplyTileSize();
                this.PlaceWindow();
                break;
            case nameof(AppSettings.ShowCards):
                this.ApplyCards();
                break;
            case nameof(AppSettings.Columns) or nameof(AppSettings.Rows) or nameof(AppSettings.Position):
                this.PlaceWindow();
                break;
            case nameof(AppSettings.Backdrop) or nameof(AppSettings.BackdropImage):
                this.ApplyBackdrop();
                break;
            case nameof(AppSettings.BackdropShade):
                Shade.Opacity = this.Settings.BackdropShade;
                break;
            case nameof(AppSettings.OpenWithHotKey) or nameof(AppSettings.HotKey):
                this.ApplyHotKeys();
                break;
            case nameof(AppSettings.ShowInTaskbar):
                this.ApplyTaskbarButton();
                break;
        }

        this.SaveSoon();
    }

    private void ApplyTileSize()
    {
        var (icon, _, _) = this.GetTileMetrics();
        var resources = Application.Current.Resources;
        resources["TileIconSize"] = icon;
        resources["TileLabelVisibility"] = this.Settings.ShowLabels ? Visibility.Visible : Visibility.Collapsed;

        // Every name takes the same height, however many lines it needs, so the icons in a row stay level.
        resources["TileLabelHeight"] = this.Settings.NameLines * NameLineHeight;
        resources["TileLabelWrapping"] = this.Settings.NameLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    private void ApplyCards()
    {
        Application.Current.Resources["TileCardOpacity"] = this.Settings.ShowCards ? 1d : 0d;
    }

    /// <summary>
    /// Listens for the key that opens the launcher and for the macro keys of its items.
    /// </summary>
    private void ApplyHotKeys()
    {
        var hotKeys = LauncherLibrary.GetMacroKeys(_viewModel.Items).ToHashSet();
        if (this.Settings.OpenWithHotKey)
        {
            hotKeys.Add(this.Settings.HotKey);
        }

        // This also runs after changes to the items that have nothing to do with their keys.
        if (hotKeys.SetEquals(_hotKeys))
        {
            return;
        }

        _hotKeys = hotKeys;
        _hotKeyListener?.Dispose();
        _hotKeyListener = hotKeys.Count > 0 ? new HotKeyListener(hotKeys, this.HotKeyPressed) : null;

        if (_hotKeyListener is { IsActive: false })
        {
            this.ShowNotice("Windows did not allow the launcher to use hot keys. Use the tray icon instead.");
        }
    }

    private void HotKeyPressed(HotKey hotKey)
    {
        if (this.Settings.OpenWithHotKey && hotKey == this.Settings.HotKey)
        {
            this.ToggleLauncher();
        }
        else if (!this.IsShowingDialog && LauncherLibrary.FindByMacroKey(_viewModel.Items, hotKey) is { } item)
        {
            // The user is in another program, and what the item opens could otherwise stay behind it.
            WindowsIntegration.ClaimLastInput();
            this.Launch(item);
        }
    }

    private void ApplyTaskbarButton()
    {
        var handle = new WindowInteropHelper(this).Handle;
        this.ShowInTaskbar = this.Settings.ShowInTaskbar;

        // A tool window stays out of Alt+Tab, but it cannot have a taskbar button.
        if (this.Settings.ShowInTaskbar)
        {
            NativeMethods.RemoveExtendedStyle(handle, NativeMethods.WsExToolWindow);
        }
        else
        {
            NativeMethods.AddExtendedStyle(handle, NativeMethods.WsExToolWindow);
        }
    }

    private void ApplyBackdrop()
    {
        Shade.Opacity = this.Settings.BackdropShade;
        _themes.AcrylicSource = this.Settings.Backdrop == LauncherBackdrop.Accent
            ? AcrylicBackdropSource.SystemAccent
            : AcrylicBackdropSource.DesktopWallpaper;

        ImageSource? image = null;
        if (this.Settings.Backdrop == LauncherBackdrop.Image && this.Settings.BackdropImage is { Length: > 0 } path)
        {
            try
            {
                // The image is blurred, so a small copy is enough.
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 480;
                bitmap.UriSource = new Uri(path);
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or UriFormatException
                                           or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                Trace.TraceWarning("The backdrop image {0} could not be read: {1}", path, ex.Message);
                this.ShowNotice("The backdrop image could not be opened, so the desktop background is used.");
            }
        }

        _themes.AcrylicImage = image;
    }

    private void SystemEvents_OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Windows sends this several times for one change, and before it finishes writing the new image.
        if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General or UserPreferenceCategory.Color)
        {
            this.Dispatcher.BeginInvoke(() =>
            {
                _wallpaperTimer.Stop();
                _wallpaperTimer.Start();
            });
        }
    }

    private void RefreshWallpaper()
    {
        _wallpaperTimer.Stop();
        var stamp = WindowsIntegration.GetWallpaperStamp();
        if (stamp != _wallpaper || this.Settings.Backdrop == LauncherBackdrop.Accent)
        {
            _wallpaper = stamp;
            _themes.RefreshAcrylic();
        }
    }

    /// <summary>
    /// Saves after a short delay, so a series of changes is written once.
    /// </summary>
    private void SaveSoon()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        App.SaveAppSettings();
    }

    #endregion

    #region Items

    private void Tile_OnClick(object sender, RoutedEventArgs e)
    {
        if (GetItem(e.OriginalSource) is { } item)
        {
            this.Activate(item);
        }
    }

    private void Tile_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (GetItem(e.OriginalSource) is not { } item || sender is not TileGrid grid)
        {
            return;
        }

        var items = this.GetParent(item);
        var index = items.IndexOf(item);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        switch (key)
        {
            case Key.Delete:
                // The focus goes back to the item when the user keeps it.
                grid.FocusItem(this.RemoveItem(item) ? Math.Min(index, items.Count - 1) : items.IndexOf(item));
                break;
            case Key.F2:
                this.ShowProperties(item);
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Alt:
                this.ShowProperties(item);
                break;
            case Key.Apps:
            case Key.F10 when Keyboard.Modifiers == ModifierKeys.Shift:
                this.ShowItemMenu(item, (FrameworkElement)e.OriginalSource, PlacementMode.Bottom);
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when Keyboard.Modifiers == ModifierKeys.Control:
                var step = key switch { Key.Left => -1, Key.Right => 1, Key.Up => -grid.Columns, _ => grid.Columns };
                var target = Math.Clamp(index + step, 0, items.Count - 1);
                if (target != index)
                {
                    items.Move(index, target);
                    grid.FocusItem(target);
                    this.SaveSoon();
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Item_OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (GetItem(e.OriginalSource) is { } item)
        {
            // An edit command has no menu of its own, so it shows the one of the item it edits.
            if ((item.Kind == LaunchItemKind.EditCommand ? item.EditTarget : item) is { } target)
            {
                this.ShowItemMenu(target, (FrameworkElement)sender, PlacementMode.MousePoint);
            }

            e.Handled = true;
        }
    }

    /// <summary>
    /// Finds the launch item that an element in a tile or a search result belongs to.
    /// </summary>
    private static LaunchItem? GetItem(object? source)
    {
        for (var element = source as DependencyObject; element is not (null or TileGrid or ListBox);
             element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
        {
            if (element is Button or ListBoxItem)
            {
                return ((FrameworkElement)element).DataContext as LaunchItem;
            }
        }

        return null;
    }

    private ObservableCollection<LaunchItem> GetParent(LaunchItem item)
    {
        return LauncherLibrary.FindFolder(_viewModel.Items, item)?.Items ?? _viewModel.Items;
    }

    private void Activate(LaunchItem item)
    {
        if (item.IsFolder)
        {
            this.OpenFolder(item);
        }
        else
        {
            this.Launch(item);
        }
    }

    private async void Launch(LaunchItem item, bool asAdministrator = false)
    {
        if (item.Kind == LaunchItemKind.EditCommand)
        {
            this.RunEditCommand(item);
            return;
        }

        if (item.Kind == LaunchItemKind.Script)
        {
            this.RunScript(item);
            return;
        }

        var launch = ItemLauncher.LaunchAsync(item, asAdministrator);

        if (!this.StaysOpen)
        {
            this.CloseLauncher();
        }

        var result = await launch;
        if (result.IsLaunched)
        {
            this.SaveSoon();
        }
        else if (result.Error is { } error)
        {
            this.OpenLauncher();
            this.ShowNotice($"{item.Name} could not be opened. {error}", "Properties", () => this.ShowProperties(item));
        }
    }

    /// <summary>
    /// Opens the editor for a script and the properties of any other item. Without an item, the user can type its name.
    /// </summary>
    private void RunEditCommand(LaunchItem command)
    {
        if (command.EditTarget is not { } item)
        {
            this.CompleteSearch(command);
        }
        else if (item.Kind == LaunchItemKind.Script)
        {
            this.EditScript(item);
        }
        else
        {
            // The command is done, and the item's name can be about to change.
            _viewModel.SearchText = "";
            this.ShowProperties(item);
        }
    }

    private async void RunScript(LaunchItem item)
    {
        if (_scripts.IsRunning(item))
        {
            // A macro key can run it while the launcher is closed.
            this.OpenLauncher();
            this.ShowNotice($"{item.Name} is still running.", "Stop", () => _scripts.Stop(item));
            return;
        }

        // Closing the launcher clears the search.
        var arguments = _viewModel.GetArguments(item);

        if (!this.StaysOpen)
        {
            this.CloseLauncher();
        }

        var run = _scripts.RunAsync(item, arguments);
        this.SaveSoon();

        if ((await run).Error is { } error)
        {
            this.OpenLauncher();
            this.ShowNotice($"{item.Name} failed. {error}", "Edit", () => this.EditScript(item));
        }
    }

    /// <summary>
    /// Opens the editor for a script, or shows the one that is already open. Saving a script that is not in the launcher
    /// adds it.
    /// </summary>
    /// <param name="item">The script.</param>
    /// <param name="folder">The folder that receives a new script, or <see langword="null"/> for the launcher itself.</param>
    private void EditScript(LaunchItem item, LaunchItem? folder = null)
    {
        this.CloseLauncher();
        var editor = Application.Current.Windows.OfType<ScriptEditorWindow>().FirstOrDefault(x => x.Item == item);

        if (editor is null)
        {
            editor = new ScriptEditorWindow(item, _scripts.Environment, this.Settings, x => this.ScriptSaved(x, folder));
            editor.Show();
        }
        else if (editor.WindowState == WindowState.Minimized)
        {
            editor.WindowState = WindowState.Normal;
        }

        editor.Activate();
    }

    private void ScriptSaved(LaunchItem item, LaunchItem? folder)
    {
        if (!this.HasItem(item))
        {
            // The folder can have been removed while the editor was open.
            var parent = folder is not null && _viewModel.Items.Contains(folder) ? folder.Items : _viewModel.Items;
            parent.Add(item);
        }

        this.ItemsChanged();
        this.SaveNow();
    }

    /// <summary>
    /// Closes every script editor, which asks the user about changes that are not saved.
    /// </summary>
    /// <returns>Whether all of them closed. It is <see langword="false"/> when the user canceled.</returns>
    internal static bool CloseScriptEditors()
    {
        foreach (var editor in Application.Current.Windows.OfType<ScriptEditorWindow>().ToList())
        {
            editor.Close();
            if (editor.IsLoaded)
            {
                return false;
            }
        }

        return true;
    }

    private bool HasItem(LaunchItem item) => this.GetParent(item).Contains(item);

    /// <summary>
    /// Removes an item after asking the user to confirm it.
    /// </summary>
    /// <returns>Whether the item was removed.</returns>
    private bool RemoveItem(LaunchItem item)
    {
        if (!this.ConfirmRemoval(item) || LauncherLibrary.Remove(_viewModel.Items, item) is not { } removed)
        {
            return false;
        }

        this.ItemsChanged();
        this.ShowNotice($"Removed {item.Name}", "Undo", () =>
        {
            // Saving a script in its editor also puts it back.
            if (!this.HasItem(item))
            {
                LauncherLibrary.Restore(_viewModel.Items, removed);
                this.ItemsChanged();
            }
        });
        return true;
    }

    private bool ConfirmRemoval(LaunchItem item)
    {
        var contents = !item.IsFolder ? "" : item.Items.Count == 1 ? " and the item in it" : $" and the {item.Items.Count} items in it";
        _dialogCount++;

        try
        {
            return MessageBox.Show(this, $"Remove {item.Name}{contents} from the launcher?", item.IsFolder ? "Remove Folder" : "Remove Item",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        finally
        {
            _dialogCount--;
            this.Activate();
        }
    }

    /// <summary>
    /// Updates everything that depends on the items after they were added, moved, or removed.
    /// </summary>
    private void ItemsChanged()
    {
        if (_viewModel.OpenFolder is { } folder && !_viewModel.Items.Contains(folder))
        {
            this.CloseFolder();
        }

        _viewModel.UpdateResults();
        this.ApplyHotKeys();
        this.SaveSoon();
    }

    /// <summary>
    /// Adds items, after asking about those that are already in the launcher.
    /// </summary>
    /// <returns>The items that were added, which is none when the user canceled.</returns>
    private async Task<IReadOnlyList<LaunchItem>> AddItemsAsync(IReadOnlyList<LaunchItem> items, ObservableCollection<LaunchItem>? parent = null, int index = int.MaxValue)
    {
        if (_isAdding)
        {
            return [];
        }

        _isAdding = true;
        _dialogCount++;

        try
        {
            var duplicates = await DuplicateFinder.FindAsync(_viewModel.Items, items);
            if (duplicates.Count > 0)
            {
                items = this.ConfirmDuplicates(items, duplicates);
            }
        }
        finally
        {
            _dialogCount--;
            _isAdding = false;
        }

        if (items.Count == 0)
        {
            return items;
        }

        parent ??= _viewModel.Items;
        index = Math.Min(index, parent.Count);

        foreach (var item in items)
        {
            parent.Insert(index++, item);
        }

        this.ItemsChanged();
        return items;
    }

    /// <summary>
    /// Asks whether to add items that are already in the launcher.
    /// </summary>
    /// <returns>The items to add.</returns>
    private IReadOnlyList<LaunchItem> ConfirmDuplicates(IReadOnlyList<LaunchItem> items, IReadOnlyList<LaunchItem> duplicates)
    {
        const int maxNames = 6;
        var names = string.Join("\n", duplicates.Take(maxNames).Select(x => $"\u2022 {x.Name}"));
        if (duplicates.Count > maxNames)
        {
            names += $"\n\u2022 {duplicates.Count - maxNames} more";
        }

        var message = duplicates.Count == 1
            ? $"{duplicates[0].Name} is already in the launcher with the same {(IconService.IsAddress(duplicates[0].Target) ? "address" : "program and arguments")}."
            : $"These are already in the launcher with the same program and arguments:\n\n{names}";
        var hasOthers = duplicates.Count < items.Count;
        message += hasOthers
            ? "\n\nAdd it all anyway? Choose No to add only what is new."
            : duplicates.Count == 1 ? "\n\nAdd it again?" : "\n\nAdd them again?";

        WindowsIntegration.BringToFront(new WindowInteropHelper(this).Handle);
        var answer = MessageBox.Show(this, message, "Already in Launcher", hasOthers ? MessageBoxButton.YesNoCancel : MessageBoxButton.OKCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel);
        this.Activate();

        return answer switch
        {
            MessageBoxResult.OK or MessageBoxResult.Yes => items,
            MessageBoxResult.No => items.Except(duplicates).ToList(),
            _ => []
        };
    }

    private void AddButton_OnClick(object sender, RoutedEventArgs e) => this.ShowAddMenu(AddButton);

    private void FolderAddButton_OnClick(object sender, RoutedEventArgs e)
    {
        // There is no open folder while its closing animation runs.
        if (_viewModel.OpenFolder is { } folder)
        {
            this.ShowAddMenu(FolderAddButton, folder);
        }
    }

    /// <summary>
    /// Shows the kinds of items that can be added.
    /// </summary>
    /// <param name="target">The button that opens the menu.</param>
    /// <param name="folder">The folder that receives the items, or <see langword="null"/> for the launcher itself.</param>
    private void ShowAddMenu(Button target, LaunchItem? folder = null)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
        menu.Items.Add(this.CreateMenuItem("Installed and Microsoft Store apps...", "\uE719", () => this.ShowAppPicker(folder)));
        menu.Items.Add(this.CreateMenuItem("Programs and files...", "\uE8E5", () => this.BrowseForFiles(folder)));
        menu.Items.Add(this.CreateMenuItem("Directories...", "\uE8B7", () => this.BrowseForDirectories(folder)));
        menu.Items.Add(this.CreateMenuItem("Web address...", "\uE774", () => this.ShowAddWebsite(folder)));
        menu.Items.Add(this.CreateMenuItem("Script...", "\uE943", () => this.EditScript(new LaunchItem { Kind = LaunchItemKind.Script }, folder)));
        menu.IsOpen = true;
    }

    private void AddApps_OnClick(object sender, RoutedEventArgs e) => this.ShowAppPicker();

    private void AddFiles_OnClick(object sender, RoutedEventArgs e) => this.BrowseForFiles();

    private async void BrowseForFiles(LaunchItem? folder = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add to Launcher",
            Multiselect = true,

            // Adding the shortcut itself keeps its name, arguments, and icon.
            DereferenceLinks = false,
            Filter = "Programs and shortcuts|*.exe;*.lnk;*.url;*.bat;*.cmd;*.ps1;*.msc;*.appref-ms|All files|*.*"
        };

        if (this.ShowDialog(dialog))
        {
            await this.AddItemsAsync(dialog.FileNames.Select(ShortcutReader.FromPath).ToList(), folder?.Items);
        }
    }

    private async void BrowseForDirectories(LaunchItem? folder = null)
    {
        var dialog = new OpenFolderDialog { Title = "Add to Launcher", Multiselect = true };
        if (this.ShowDialog(dialog))
        {
            await this.AddItemsAsync(dialog.FolderNames.Select(ShortcutReader.FromPath).ToList(), folder?.Items);
        }
    }

    /// <summary>
    /// Shows a Windows dialog without letting the launcher close while the dialog has the focus.
    /// </summary>
    private bool ShowDialog(CommonDialog dialog)
    {
        _dialogCount++;

        try
        {
            return dialog.ShowDialog(this) == true;
        }
        finally
        {
            _dialogCount--;
            this.Activate();
        }
    }

    private void ShowItemMenu(LaunchItem item, FrameworkElement target, PlacementMode placement)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = placement };

        if (item.IsFolder)
        {
            menu.Items.Add(this.CreateMenuItem("Open", "\uE8B7", () => this.OpenFolder(item)));
            menu.Items.Add(this.CreateMenuItem("Rename", "\uE8AC", () =>
            {
                this.OpenFolder(item);
                FolderTitle.Focus();
                FolderTitle.SelectAll();
            }));
            menu.Items.Add(this.CreateMenuItem("Ungroup", "\uE8A9", () =>
            {
                LauncherLibrary.Ungroup(_viewModel.Items, item);
                this.ItemsChanged();
            }));
        }
        else
        {
            if (item.Kind == LaunchItemKind.Script)
            {
                menu.Items.Add(_scripts.IsRunning(item)
                    ? this.CreateMenuItem("Stop", "\uE71A", () => _scripts.Stop(item))
                    : this.CreateMenuItem("Run", "\uE768", () => this.Launch(item)));
                menu.Items.Add(this.CreateMenuItem("Edit", "\uE70F", () => this.EditScript(item)));
            }
            else
            {
                menu.Items.Add(this.CreateMenuItem("Open", "\uE8A7", () => this.Launch(item)));
            }

            if (item.Kind == LaunchItemKind.File && !IconService.IsAddress(item.Target))
            {
                menu.Items.Add(this.CreateMenuItem("Run as administrator", "\uE7EF", () => this.Launch(item, true)));
                menu.Items.Add(this.CreateMenuItem("Open file location", "\uE838", () => this.OpenFileLocation(item)));
            }

            if (LauncherLibrary.FindFolder(_viewModel.Items, item) is not null)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(this.CreateMenuItem("Move out of folder", "\uE8DE", () =>
                {
                    LauncherLibrary.MoveOutOfFolder(_viewModel.Items, item);
                    this.ItemsChanged();
                }));
            }
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(this.CreateMenuItem("Properties", "\uE946", () => this.ShowProperties(item)));
        menu.Items.Add(this.CreateMenuItem(item.IsFolder ? "Remove folder and its items" : "Remove", "\uE74D", () => this.RemoveItem(item)));
        menu.IsOpen = true;
    }

    private MenuItem CreateMenuItem(string header, string glyph, Action action)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, IconGlyphFont);
        var item = new MenuItem { Header = header, Icon = icon };
        item.Click += (_, _) => action();
        return item;
    }

    private void OpenFileLocation(LaunchItem item)
    {
        var path = IconService.FindOnPath(Environment.ExpandEnvironmentVariables(item.Target).Trim('"'));
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            this.ShowNotice($"{path} was not found.");
            return;
        }

        Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
        if (!_viewModel.IsPinned)
        {
            this.CloseLauncher();
        }
    }

    #endregion

    #region Search and keyboard

    private void ViewModel_OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(LauncherViewModel.IsSearching):
                PinnedView.Visibility = _viewModel.IsSearching ? Visibility.Collapsed : Visibility.Visible;
                ResultsView.Visibility = _viewModel.IsSearching ? Visibility.Visible : Visibility.Collapsed;
                break;
            case nameof(LauncherViewModel.Results):
                ResultsList.SelectedIndex = _viewModel.Results.Count > 0 ? 0 : -1;
                break;
        }
    }

    private void Window_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.GoBack();
            e.Handled = true;
            return;
        }

        if (SheetLayer.IsVisible)
        {
            return;
        }

        if (FolderTitle.IsKeyboardFocused && e.Key == Key.Enter)
        {
            FolderGrid.FocusItem(0);
            e.Handled = true;
        }
        else if (SearchInput.IsKeyboardFocused)
        {
            e.Handled = this.NavigateFromSearch(e.Key);
        }
    }

    /// <summary>
    /// Leaves whatever the user opened last: a drag, a panel, a folder, a search, or the launcher itself.
    /// </summary>
    private void GoBack()
    {
        if (_drag is not null)
        {
            this.CancelDrag();
        }
        else if (SheetLayer.IsVisible)
        {
            this.CloseSheet();
        }
        else if (_viewModel.OpenFolder is not null)
        {
            this.CloseFolder();
        }
        else if (_viewModel.SearchText.Length > 0)
        {
            _viewModel.SearchText = "";
            SearchInput.Focus();
        }
        else
        {
            this.CloseLauncher();
        }
    }

    private bool NavigateFromSearch(Key key)
    {
        if (!_viewModel.IsSearching)
        {
            if (key == Key.Down)
            {
                PinnedGrid.FocusItem(PinnedGrid.PageIndex * PinnedGrid.Columns * PinnedGrid.Rows);
                return true;
            }

            return false;
        }

        switch (key)
        {
            case Key.Down or Key.Up when _viewModel.Results.Count > 0:
                var step = key == Key.Down ? 1 : -1;
                ResultsList.SelectedIndex = Math.Clamp(ResultsList.SelectedIndex + step, 0, _viewModel.Results.Count - 1);
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
                return true;
            case Key.Tab when Keyboard.Modifiers == ModifierKeys.None && ResultsList.SelectedItem is LaunchItem
                { Kind: LaunchItemKind.Script or LaunchItemKind.EditCommand } script:
                this.CompleteSearch(script);
                return true;
            case Key.Enter:
                if (ResultsList.SelectedItem is LaunchItem item)
                {
                    this.Launch(item);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Completes the name of a script or an edit command in the search box, so the user can type what follows it.
    /// </summary>
    private void CompleteSearch(LaunchItem item)
    {
        _viewModel.CompleteScript(item);
        SearchInput.Focus();
        SearchInput.CaretIndex = SearchInput.Text.Length;
    }

    private void Window_OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        // Typing anywhere starts a search, unless the text belongs to another box.
        if (Keyboard.FocusedElement is TextBox || SheetLayer.IsVisible || _viewModel.OpenFolder is not null
            || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0]))
        {
            return;
        }

        SearchInput.Focus();
        _viewModel.SearchText += e.Text;
        SearchInput.CaretIndex = SearchInput.Text.Length;
        e.Handled = true;
    }

    private void Results_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (GetItem(e.OriginalSource) is { } item)
        {
            this.Launch(item);
            e.Handled = true;
        }
    }

    #endregion

    #region Folders, panels, and notices

    private void OpenFolder(LaunchItem folder)
    {
        // Grow from the folder's tile. The grid shows another page, or search results, when the tile is not visible.
        var origin = new Point(0.5, 0.5);
        if (PinnedGrid.IsVisible && PinnedGrid.ItemContainerGenerator.ContainerFromItem(folder) is FrameworkElement tile)
        {
            var center = tile.TranslatePoint(new Point(tile.ActualWidth / 2, tile.ActualHeight / 2), LauncherPanel);
            origin = new Point(Math.Clamp(center.X / LauncherPanel.ActualWidth, 0, 1), Math.Clamp(center.Y / LauncherPanel.ActualHeight, 0, 1));
        }

        _viewModel.OpenFolder = folder;
        FolderGrid.ItemsSource = folder.Items;
        FolderGrid.JumpToPage(0);
        FolderCard.RenderTransformOrigin = origin;
        FolderLayer.Visibility = Visibility.Visible;
        Motion.Set(FolderLayer, OpacityProperty, 0);
        Motion.Set(FolderScale, ScaleTransform.ScaleXProperty, 0.8);
        Motion.Set(FolderScale, ScaleTransform.ScaleYProperty, 0.8);
        Motion.Animate(FolderLayer, OpacityProperty, 1, 160);
        Motion.Animate(FolderScale, ScaleTransform.ScaleXProperty, 1, 260);
        Motion.Animate(FolderScale, ScaleTransform.ScaleYProperty, 1, 260);
        FolderGrid.FocusItem(0);
    }

    private void CloseFolder()
    {
        if (_viewModel.OpenFolder is not { } folder)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(folder.Name))
        {
            folder.Name = "Folder";
        }

        // Its name can have been edited.
        this.SaveSoon();
        _viewModel.OpenFolder = null;
        PinnedGrid.FocusItem(_viewModel.Items.IndexOf(folder));
        Motion.Animate(FolderScale, ScaleTransform.ScaleXProperty, 0.88, 130, true);
        Motion.Animate(FolderScale, ScaleTransform.ScaleYProperty, 0.88, 130, true);
        Motion.Animate(FolderLayer, OpacityProperty, 0, 130, true, () =>
        {
            if (_viewModel.OpenFolder is null)
            {
                FolderLayer.Visibility = Visibility.Collapsed;
                FolderGrid.ItemsSource = null;
            }
        });
    }

    private void FolderBackground_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => this.CloseFolder();

    private void ShowSheet(string title, FrameworkElement content)
    {
        SheetTitle.Text = title;
        SheetContent.Content = content;
        SheetLayer.Visibility = Visibility.Visible;
        Motion.Set(SheetLayer, OpacityProperty, 0);
        Motion.Set(SheetOffset, TranslateTransform.YProperty, 36);
        Motion.Animate(SheetLayer, OpacityProperty, 1, 160);
        Motion.Animate(SheetOffset, TranslateTransform.YProperty, 0, 300);
        this.Dispatcher.BeginInvoke(() => content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)), DispatcherPriority.Input);
    }

    private void CloseSheet()
    {
        var content = SheetContent.Content;
        Motion.Animate(SheetOffset, TranslateTransform.YProperty, 24, 130, true);
        Motion.Animate(SheetLayer, OpacityProperty, 0, 130, true, () =>
        {
            // Another panel can have opened during the animation.
            if (ReferenceEquals(SheetContent.Content, content))
            {
                SheetLayer.Visibility = Visibility.Collapsed;
                SheetContent.Content = null;
            }
        });

        if (_viewModel.OpenFolder is null)
        {
            SearchInput.Focus();
        }
        else
        {
            FolderGrid.FocusItem(0);
        }
    }

    private void CloseSheet_OnClick(object sender, RoutedEventArgs e) => this.CloseSheet();

    private void SheetBackground_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => this.CloseSheet();

    private void Settings_OnClick(object sender, RoutedEventArgs e) => this.ShowSettings();

    private void ShowSettings()
    {
        var panel = new SettingsPanel(this.Settings, this.ShowDialog);
        panel.FolderRequested += (_, _) => this.OpenSettingsFolder();
        panel.BackupRequested += (_, _) => this.BackUpSettings();
        this.ShowSheet("Settings", panel);
    }

    private void OpenSettingsFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo(App.SettingsFolder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            this.ShowNotice($"The settings folder could not be opened. {ex.Message}");
            return;
        }

        if (!_viewModel.IsPinned)
        {
            this.CloseLauncher();
        }
    }

    private void BackUpSettings()
    {
        try
        {
            this.ShowNotice($"Saved {Path.GetFileName(App.BackUpSettings())}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            this.ShowNotice($"The settings could not be backed up. {ex.Message}");
        }
    }

    private void ShowProperties(LaunchItem item)
    {
        var panel = new PropertiesPanel(item, this.Settings, this.ShowDialog);
        panel.Finished += (_, isSaved) =>
        {
            if (isSaved)
            {
                this.ItemsChanged();
            }

            this.CloseSheet();
        };
        this.ShowSheet("Properties", panel);
    }

    private void ShowAddWebsite(LaunchItem? folder = null)
    {
        var item = new LaunchItem();
        var panel = new PropertiesPanel(item, this.Settings, this.ShowDialog);
        panel.Finished += async (_, isSaved) =>
        {
            // The panel stays open when the user does not want to add an address a second time.
            if (isSaved && (await this.AddItemsAsync([item], folder?.Items)).Count == 0)
            {
                return;
            }

            this.CloseSheet();
            if (isSaved)
            {
                this.ShowLastPage();
            }
        };
        this.ShowSheet("Add web address", panel);
    }

    private void ShowAppPicker(LaunchItem? folder = null)
    {
        var panel = new AppPickerPanel();
        panel.Chosen += async (_, items) =>
        {
            // After a cancel the panel stays open with the same apps selected.
            if ((await this.AddItemsAsync(items, folder?.Items)).Count == 0)
            {
                return;
            }

            this.CloseSheet();
            this.ShowLastPage();
        };
        this.ShowSheet("Add apps", panel);
    }

    /// <summary>
    /// Turns to the page with the items that were just added, in the open folder if there is one.
    /// </summary>
    private void ShowLastPage()
    {
        var grid = _viewModel.OpenFolder is null ? PinnedGrid : FolderGrid;
        grid.PageIndex = grid.PageCount - 1;
    }

    private void ShowNotice(string message, string? actionText = null, Action? action = null)
    {
        _noticeAction = action;
        NoticeText.Text = message;
        NoticeAction.Content = actionText;
        NoticeAction.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        Notice.Visibility = Visibility.Visible;
        Motion.Animate(Notice, OpacityProperty, 1, 180);
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    private void HideNotice()
    {
        _noticeTimer.Stop();
        Motion.Animate(Notice, OpacityProperty, 0, 150, true, () =>
        {
            if (!_noticeTimer.IsEnabled)
            {
                Notice.Visibility = Visibility.Collapsed;
            }
        });
    }

    private void NoticeAction_OnClick(object sender, RoutedEventArgs e)
    {
        var action = _noticeAction;
        this.HideNotice();
        action?.Invoke();
    }

    #endregion
}
