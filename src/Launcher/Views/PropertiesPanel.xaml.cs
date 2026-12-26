/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows.Data;
using Launcher.Controls;
using Microsoft.Win32;

namespace Launcher.Views;

/// <summary>
/// Edits a launch item's properties. Changes are made to a copy until the user saves them.
/// </summary>
public partial class PropertiesPanel : UserControl
{
    private readonly LaunchItem _item;
    private readonly LaunchItem _draft;
    private readonly AppSettings _settings;
    private readonly Func<CommonDialog, bool> _showDialog;
    private readonly bool _hasTarget;
    private readonly bool _isWebsite;
    private readonly DispatcherTimer _typingTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private string _suggestedName = "";
    private bool _isIconNew;

    /// <param name="item">The item to edit. One without a target is a website that is being added.</param>
    /// <param name="settings">The settings that remember the folder icons are chosen from.</param>
    /// <param name="showDialog">Shows a Windows dialog over the launcher and returns whether the user confirmed it.</param>
    public PropertiesPanel(LaunchItem item, AppSettings settings, Func<CommonDialog, bool> showDialog)
    {
        _item = item;
        _settings = settings;
        _showDialog = showDialog;
        _draft = item.CreateDraft();
        _hasTarget = item.Kind is LaunchItemKind.File or LaunchItemKind.App;

        if (item.IsFolder)
        {
            // Lets the preview show the folder's icons. The draft's items are never copied back.
            _draft.Items = [.. item.Items];
        }

        this.InitializeComponent();
        this.DataContext = _draft;
        Usage.Text = GetUsage(item);
        AliasFields.Visibility = item.IsFolder ? Visibility.Collapsed : Visibility.Visible;
        MacroKeyFields.Visibility = AliasFields.Visibility;
        MacroKeyBox.FindConflict = this.FindMacroKeyConflict;
        MacroKeyBox.HotKeyChanged += (_, _) => this.UpdateClearButton();
        this.UpdateClearButton();
        TargetFields.Visibility = _hasTarget ? Visibility.Visible : Visibility.Collapsed;
        ProgramFields.Visibility = item.Kind == LaunchItemKind.File ? Visibility.Visible : Visibility.Collapsed;

        if (item.Kind == LaunchItemKind.App)
        {
            TargetLabel.Text = "App ID";
            TargetField.IsReadOnly = true;
            BrowseTarget.Visibility = Visibility.Collapsed;
        }

        var isNew = _hasTarget && item.Target.Length == 0;
        _isWebsite = isNew || (item.Kind == LaunchItemKind.File && WebsiteIcons.IsWebsite(item.Target));
        if (_isWebsite)
        {
            this.ShowWebsiteFields(isNew);
        }
    }

    /// <summary>
    /// Occurs when the user is done. The value indicates whether the changes were saved.
    /// </summary>
    public event EventHandler<bool>? Finished;

    private static string GetUsage(LaunchItem item)
    {
        if (item.IsFolder)
        {
            return $"{item.Items.Count} {(item.Items.Count == 1 ? "item" : "items")}, added {item.DateAdded.LocalDateTime:d}";
        }

        return item.LaunchCount == 0
            ? $"Not launched yet, added {item.DateAdded.LocalDateTime:d}"
            : $"Launched {item.LaunchCount:N0} {(item.LaunchCount == 1 ? "time" : "times")}, last on {item.LastLaunched?.LocalDateTime:g}";
    }

    /// <summary>
    /// Returns what a key already does in the launcher, or <see langword="null"/> when it is free.
    /// </summary>
    private string? FindMacroKeyConflict(HotKey key)
    {
        if (key == _settings.HotKey)
        {
            return $"{key} is the hot key of the launcher itself";
        }

        return LauncherLibrary.FindByMacroKey(_settings.Items, key, _item) is { } other
            ? $"{key} already opens {other.Name}"
            : null;
    }

    private void UpdateClearButton() => ClearMacroKey.Visibility = MacroKeyBox.HotKey is null ? Visibility.Collapsed : Visibility.Visible;

    private void ClearMacroKey_OnClick(object sender, RoutedEventArgs e)
    {
        MacroKeyBox.SetCurrentValue(HotKeyBox.HotKeyProperty, null);
        MacroKeyBox.Focus();
    }

    private void ShowWebsiteFields(bool isNew)
    {
        TargetLabel.Text = "Web address";
        BrowseTarget.Visibility = ArgumentsFields.Visibility = ProgramFields.Visibility = Visibility.Collapsed;
        ResetIcon.Content = "Get website's icon";
        ResetIcon.IsEnabled = !isNew;

        // The address is read here instead, so that completing it does not change the text while the user types.
        BindingOperations.ClearBinding(TargetField, TextBox.TextProperty);
        TargetField.Text = _draft.Target;
        TargetField.TextChanged += (_, _) =>
        {
            AddressError.Visibility = Visibility.Collapsed;
            _typingTimer.Stop();
            _typingTimer.Start();
        };
        _typingTimer.Tick += (_, _) => this.ReadAddress();
        this.Unloaded += (_, _) => _typingTimer.Stop();

        if (isNew)
        {
            Usage.Text = "The website's own icon is used unless you choose another one.";
            SaveButton.Content = "Add";
            Fields.Children.Remove(TargetFields);
            Fields.Children.Insert(Fields.Children.IndexOf(NameFields), TargetFields);
            this.Loaded += (_, _) => this.Dispatcher.BeginInvoke(() => TargetField.Focus(), DispatcherPriority.ContextIdle);
        }
    }

    /// <summary>
    /// Copies the address to the draft, which shows its icon, and suggests a name.
    /// </summary>
    /// <returns>Whether the text is a web address.</returns>
    private bool ReadAddress()
    {
        _typingTimer.Stop();
        if (ShortcutReader.FromTypedAddress(TargetField.Text) is not { } website)
        {
            ResetIcon.IsEnabled = false;
            return false;
        }

        ResetIcon.IsEnabled = true;
        if (_draft.Target != website.Target)
        {
            _draft.Target = website.Target;
            _draft.IconLocation = null;
            _draft.ReloadIcon();
        }

        if (string.IsNullOrWhiteSpace(_draft.Name) || _draft.Name == _suggestedName)
        {
            _draft.Name = _suggestedName = website.Name;
        }

        return true;
    }

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isWebsite && !this.ReadAddress())
        {
            AddressError.Visibility = Visibility.Visible;
            TargetField.Focus();
            return;
        }

        // Enter saves without moving the focus out of the box, which is when a box normally updates its property.
        TargetField.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        ArgumentsField.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (Keyboard.FocusedElement is TextBox box)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }

        if (string.IsNullOrWhiteSpace(_draft.Name))
        {
            NameField.Focus();
            return;
        }

        if (_hasTarget && string.IsNullOrWhiteSpace(_draft.Target))
        {
            TargetField.Focus();
            return;
        }

        if (_draft.Target != _item.Target)
        {
            // The old shortcut's icon does not belong to the new target.
            _draft.IconLocation = null;
        }

        _item.ApplyDraft(_draft);
        if (_isIconNew)
        {
            _item.ReloadIcon();
        }

        this.Finished?.Invoke(this, true);
    }

    private void Cancel_OnClick(object sender, RoutedEventArgs e) => this.Finished?.Invoke(this, false);

    private void ChangeIcon_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an icon",
            Filter = "Images and icons|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.exe;*.dll|All files|*.*"
        };

        // The folder can be gone, such as one on a drive that is no longer connected.
        if (Directory.Exists(_settings.LastIconFolder))
        {
            dialog.InitialDirectory = _settings.LastIconFolder;
        }

        if (_showDialog(dialog))
        {
            _draft.CustomIcon = dialog.FileName;
            _settings.LastIconFolder = Path.GetDirectoryName(dialog.FileName);
        }
    }

    private async void ResetIcon_OnClick(object sender, RoutedEventArgs e)
    {
        _draft.CustomIcon = null;
        if (!_isWebsite || !this.ReadAddress())
        {
            return;
        }

        // Asking again also replaces an icon that the website changed since it was added.
        _draft.IconLocation = null;
        Usage.Text = "Getting the icon...";
        var target = _draft.Target;
        var isFound = await WebsiteIcons.Default.DownloadAsync(target);

        if (target == _draft.Target)
        {
            _isIconNew |= isFound;
            _draft.ReloadIcon();
            Usage.Text = isFound ? "This is the website's icon." : "No icon could be downloaded from the website.";
        }
    }

    private void BrowseTarget_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose a program or file", Filter = "Programs|*.exe;*.bat;*.cmd;*.msc|All files|*.*" };
        if (_showDialog(dialog))
        {
            _draft.Target = dialog.FileName;
            _draft.IconLocation = null;
            _draft.ReloadIcon();
        }
    }

    private void BrowseDirectory_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the directory to start in" };
        if (_showDialog(dialog))
        {
            _draft.WorkingDirectory = dialog.FolderName;
        }
    }
}
