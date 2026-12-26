/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Security;
using Microsoft.Win32;

namespace Launcher.Views;

/// <summary>
/// Edits the launcher's settings. Every change applies immediately.
/// </summary>
public partial class SettingsPanel : UserControl
{
    private readonly AppSettings _settings;
    private readonly Func<CommonDialog, bool> _showDialog;
    private bool _isLoading = true;

    /// <summary>
    /// Occurs when the user asks to open the folder that holds the settings file.
    /// </summary>
    public event EventHandler? FolderRequested;

    /// <summary>
    /// Occurs when the user asks for a backup of the settings file.
    /// </summary>
    public event EventHandler? BackupRequested;

    /// <param name="settings">The settings to edit.</param>
    /// <param name="showDialog">Shows a Windows dialog over the launcher and returns whether the user confirmed it.</param>
    public SettingsPanel(AppSettings settings, Func<CommonDialog, bool> showDialog)
    {
        _settings = settings;
        _showDialog = showDialog;
        this.InitializeComponent();

        // Set the ranges before the bindings, or the sliders' default ranges would change the saved values.
        (ColumnsSlider.Minimum, ColumnsSlider.Maximum) = (AppSettings.MinColumns, AppSettings.MaxColumns);
        (RowsSlider.Minimum, RowsSlider.Maximum) = (AppSettings.MinRows, AppSettings.MaxRows);
        (NameLinesSlider.Minimum, NameLinesSlider.Maximum) = (AppSettings.MinNameLines, AppSettings.MaxNameLines);
        this.DataContext = settings;

        StartupSwitch.IsOn = WindowsIntegration.StartsWithWindows;
        HotKeyBox.FindConflict = keys => LauncherLibrary.FindByMacroKey(settings.Items, keys) is { } item ? $"{keys} already opens {item.Name}" : null;
        HotKeyBox.HotKeyChanged += (_, _) => this.UpdateResetButton();
        this.UpdateResetButton();
        _isLoading = false;
    }

    private void UpdateResetButton() => ResetHotKeyButton.Visibility = HotKeyBox.HotKey == HotKey.Default ? Visibility.Collapsed : Visibility.Visible;

    private void ResetHotKey_OnClick(object sender, RoutedEventArgs e)
    {
        HotKeyBox.TrySetHotKey(HotKey.Default);
        HotKeyBox.Focus();
    }

    private void StartupSwitch_OnToggled(object sender, RoutedPropertyChangedEventArgs<bool> e)
    {
        if (_isLoading)
        {
            return;
        }

        try
        {
            WindowsIntegration.StartsWithWindows = e.NewValue;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            _isLoading = true;
            StartupSwitch.IsOn = !e.NewValue;
            StartupSwitch.ToolTip = $"Windows did not allow the change. {ex.Message}";
            _isLoading = false;
        }
    }

    private void OpenFolder_OnClick(object sender, RoutedEventArgs e) => this.FolderRequested?.Invoke(this, EventArgs.Empty);

    private void BackUp_OnClick(object sender, RoutedEventArgs e) => this.BackupRequested?.Invoke(this, EventArgs.Empty);

    private void ChooseImage_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a backdrop image",
            Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp|All files|*.*"
        };

        if (_showDialog(dialog))
        {
            _settings.BackdropImage = dialog.FileName;
            _settings.Backdrop = LauncherBackdrop.Image;
        }
    }
}
