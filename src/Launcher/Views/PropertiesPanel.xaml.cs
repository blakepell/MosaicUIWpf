/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Microsoft.Win32;

namespace Launcher.Views;

/// <summary>
/// Edits a launch item's properties. Changes are made to a copy until the user saves them.
/// </summary>
public partial class PropertiesPanel : UserControl
{
    private readonly LaunchItem _item;
    private readonly LaunchItem _draft;
    private readonly Func<CommonDialog, bool> _showDialog;

    /// <param name="item">The item to edit.</param>
    /// <param name="showDialog">Shows a Windows dialog over the launcher and returns whether the user confirmed it.</param>
    public PropertiesPanel(LaunchItem item, Func<CommonDialog, bool> showDialog)
    {
        _item = item;
        _showDialog = showDialog;
        _draft = item.CreateDraft();

        if (item.IsFolder)
        {
            // Lets the preview show the folder's icons. The draft's items are never copied back.
            _draft.Items = [.. item.Items];
        }

        this.InitializeComponent();
        this.DataContext = _draft;
        Usage.Text = GetUsage(item);
        TargetFields.Visibility = item.IsFolder ? Visibility.Collapsed : Visibility.Visible;
        ProgramFields.Visibility = item.Kind == LaunchItemKind.File ? Visibility.Visible : Visibility.Collapsed;

        if (item.Kind == LaunchItemKind.App)
        {
            TargetLabel.Text = "App ID";
            TargetField.IsReadOnly = true;
            BrowseTarget.Visibility = Visibility.Collapsed;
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

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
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

        if (!_draft.IsFolder && string.IsNullOrWhiteSpace(_draft.Target))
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

        if (_showDialog(dialog))
        {
            _draft.CustomIcon = dialog.FileName;
        }
    }

    private void ResetIcon_OnClick(object sender, RoutedEventArgs e) => _draft.CustomIcon = null;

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
