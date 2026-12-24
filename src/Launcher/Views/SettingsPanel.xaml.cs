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
using System.Windows.Automation;
using Microsoft.Win32;

namespace Launcher.Views;

/// <summary>
/// Edits the launcher's settings. Every change applies immediately.
/// </summary>
public partial class SettingsPanel : UserControl
{
    private readonly AppSettings _settings;
    private readonly Func<CommonDialog, bool> _showDialog;
    private HotKeyRecorder? _recorder;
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
        this.StopRecording();
        this.Unloaded += (_, _) => this.StopRecording();
        _isLoading = false;
    }

    private void HotKey_OnClick(object sender, RoutedEventArgs e)
    {
        if (_recorder is not null)
        {
            this.StopRecording();
            return;
        }

        // Losing the keyboard focus ends the recording, and a click through UI Automation does not set it.
        HotKeyButton.Focus();
        _recorder = new HotKeyRecorder(keys => this.ShowHotKey($"{keys} ..."), this.FinishRecording);

        if (!_recorder.IsActive)
        {
            this.StopRecording("Windows did not allow the launcher to read the keys");
            return;
        }

        this.ShowHotKey("Press the keys...");
        HotKeyItem.Description = "Release them to save. Esc cancels.";
    }

    private void FinishRecording(HotKey? hotKey, string? problem)
    {
        if (hotKey is not null)
        {
            _settings.HotKey = hotKey;
        }

        this.StopRecording(problem);
    }

    private void StopRecording(string? problem = null)
    {
        _recorder?.Dispose();
        _recorder = null;
        this.ShowHotKey(_settings.HotKey.ToString());
        ResetHotKeyButton.Visibility = _settings.HotKey == HotKey.Default ? Visibility.Collapsed : Visibility.Visible;
        HotKeyItem.Description = problem ?? "Click to change it. Use up to three keys.";
    }

    private void ShowHotKey(string text)
    {
        HotKeyButton.Content = text;
        AutomationProperties.SetName(HotKeyButton, $"Hot key, {text}");
    }

    private void HotKeyButton_OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_recorder is not null)
        {
            this.StopRecording();
        }
    }

    private void ResetHotKey_OnClick(object sender, RoutedEventArgs e)
    {
        _settings.HotKey = HotKey.Default;
        this.StopRecording();
        HotKeyButton.Focus();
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
