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
using System.Windows;
using System.Windows.Controls;
using Mosaic.UI.Wpf.Controls;

namespace MusicVault;

/// <summary>
/// Shows a song's audio file tags beside its database values and copies values between them.
/// </summary>
public partial class TrackPropertiesPanel : UserControl
{
    private readonly TrackProperties _properties;
    private readonly Func<TrackEdits, TrackEdits, Task> _save;

    internal TrackPropertiesPanel(TrackProperties properties, Func<TrackEdits, TrackEdits, Task> save)
    {
        _properties = properties;
        _save = save;
        InitializeComponent();
        FileProblem.Visibility = properties.FileError is null ? Visibility.Collapsed : Visibility.Visible;
        DataContext = properties;
    }

    private static TrackPropertyRow Row(object sender) => (TrackPropertyRow)((FrameworkElement)sender).DataContext;

    private void CopyToFile(object sender, RoutedEventArgs e) => Row(sender).FileValue = Row(sender).DatabaseValue;

    private void CopyToDatabase(object sender, RoutedEventArgs e) => Row(sender).DatabaseValue = Row(sender).FileValue;

    private void CopyAllToFile(object sender, RoutedEventArgs e) => _properties.CopyAllToFile();

    private void CopyAllToDatabase(object sender, RoutedEventArgs e) => _properties.CopyAllToDatabase();

    private void FillFromFileName(object sender, RoutedEventArgs e) => _properties.FillFromFileName();

    private void Cancel(object sender, RoutedEventArgs e) => ModalDialog.FindHost(this)?.Close(false);

    private async void Save(object sender, RoutedEventArgs e)
    {
        // The fields are disabled while a save is running.
        if (!Fields.IsEnabled)
        {
            return;
        }
        var invalid = _properties.TryReadEdits(out var file, out var database);
        ShowProblem(invalid);
        if (invalid is not null)
        {
            return;
        }

        Fields.IsEnabled = false;
        try
        {
            await _save(file, database);
            ModalDialog.FindHost(this)?.Close(true);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Could not save song properties: {0}", ex);
            ShowProblem($"Could not save the changes. {ex.Message}");
        }
        finally
        {
            Fields.IsEnabled = true;
        }
    }

    private void ShowProblem(string? message)
    {
        Problem.Text = message ?? "";
        Problem.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
