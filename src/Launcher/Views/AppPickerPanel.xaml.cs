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
using System.Runtime.InteropServices;

namespace Launcher.Views;

/// <summary>
/// Chooses installed apps to add, including Microsoft Store apps that have no file to browse to.
/// </summary>
public partial class AppPickerPanel : UserControl
{
    private readonly HashSet<InstalledApp> _chosen = [];
    private IReadOnlyList<InstalledApp> _apps = [];
    private bool _isFiltering;

    public AppPickerPanel()
    {
        this.InitializeComponent();
        this.Loaded += this.AppPickerPanel_OnLoaded;
    }

    /// <summary>
    /// Occurs when the user adds the apps they chose.
    /// </summary>
    public event EventHandler<IReadOnlyList<LaunchItem>>? Chosen;

    private async void AppPickerPanel_OnLoaded(object sender, RoutedEventArgs e)
    {
        this.Loaded -= this.AppPickerPanel_OnLoaded;

        try
        {
            _apps = await AppCatalog.GetAppsAsync();
        }
        catch (Exception ex) when (ex is COMException or NotSupportedException or InvalidCastException
                                       or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Trace.TraceWarning("Installed apps could not be listed: {0}", ex.Message);
            Status.Text = $"Windows could not list your apps. {ex.Message}";
            return;
        }

        this.Filter();
    }

    /// <summary>
    /// Shows the apps that match the search box. Apps that were already chosen stay chosen while they are hidden.
    /// </summary>
    private void Filter()
    {
        var text = FilterInput.Text.Trim();
        var apps = _apps.Where(x => (DesktopApps.IsChecked == true || AppCatalog.IsPackaged(x.Item.Target))
                                    && x.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();
        _isFiltering = true;
        AppsList.ItemsSource = apps;

        foreach (var app in apps.Where(_chosen.Contains))
        {
            AppsList.SelectedItems.Add(app);
        }

        _isFiltering = false;
        this.UpdateStatus();
    }

    private void UpdateStatus()
    {
        Status.Text = _chosen.Count > 0 ? $"{_chosen.Count} selected" : $"{AppsList.Items.Count} apps";
        AddButton.IsEnabled = _chosen.Count > 0;
    }

    private void FilterInput_OnTextChanged(object sender, TextChangedEventArgs e) => this.Filter();

    private void DesktopApps_OnChanged(object sender, RoutedEventArgs e) => this.Filter();

    private void AppsList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isFiltering)
        {
            return;
        }

        _chosen.ExceptWith(e.RemovedItems.Cast<InstalledApp>());
        _chosen.UnionWith(e.AddedItems.Cast<InstalledApp>());
        this.UpdateStatus();
    }

    private void AppsList_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // The two clicks selected the app and cleared it again.
        if ((e.OriginalSource as FrameworkElement)?.DataContext is InstalledApp app)
        {
            _chosen.Add(app);
            this.Add();
        }
    }

    private void Add_OnClick(object sender, RoutedEventArgs e) => this.Add();

    private void Add()
    {
        var items = _apps.Where(_chosen.Contains).Select(x => x.Item).ToList();
        foreach (var item in items)
        {
            item.DateAdded = DateTimeOffset.Now;
        }

        this.Chosen?.Invoke(this, items);
    }
}
