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
using System.Windows.Media.Imaging;
using Argus.Memory;
using Mosaic.UI.Wpf.Themes;
using MosaicWpfDemo.Common;
using MosaicMosaicThemeMode = Mosaic.UI.Wpf.MosaicThemeMode;

namespace MosaicWpfDemo.Views
{
    public partial class ThemeSettingsView
    {
        private bool _syncingThemeControls;

        public ThemeSettingsView()
        {
            InitializeComponent();
        }

        private void ThemeSettingsView_OnLoaded(object sender, RoutedEventArgs e)
        {
            SyncThemeEditorFromManager();
        }

        private void MosaicThemeModeSelector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingThemeControls)
            {
                return;
            }

            if (MosaicThemeModeSelector.SelectedItem is not ComboBoxItem selected || selected.Tag is not string selectedTheme)
            {
                return;
            }

            if (!Enum.TryParse<MosaicMosaicThemeMode>(selectedTheme, ignoreCase: true, out var mode))
            {
                return;
            }

            var manager = AppServices.GetService<ThemeManager>();
            if (manager == null)
            {
                return;
            }

            manager.Theme = mode;
            PersistTheme(mode);
            AcrylicOptions.Visibility = mode == MosaicMosaicThemeMode.Acrylic ? Visibility.Visible : Visibility.Collapsed;
        }

        private void NativeStylesCheckBox_OnClick(object sender, RoutedEventArgs e)
        {
            if (_syncingThemeControls)
            {
                return;
            }

            var manager = AppServices.GetService<ThemeManager>();
            if (manager == null)
            {
                return;
            }

            manager.Native = NativeStylesCheckBox.IsChecked == true;
        }

        private void SystemColorsCheckBox_OnClick(object sender, RoutedEventArgs e)
        {
            if (_syncingThemeControls)
            {
                return;
            }

            var manager = AppServices.GetService<ThemeManager>();
            if (manager == null)
            {
                return;
            }

            manager.SystemColors = SystemColorsCheckBox.IsChecked == true;
        }

        private void RoundedButtonsCheckBox_OnClick(object sender, RoutedEventArgs e)
        {
            if (!_syncingThemeControls && AppServices.GetService<ThemeManager>() is { } manager)
            {
                manager.UseRoundedButtons = RoundedButtonsCheckBox.IsChecked == true;
            }
        }

        private void AcrylicSourceSelector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_syncingThemeControls && AcrylicSourceSelector.SelectedItem is ComboBoxItem { Tag: AcrylicBackdropSource source }
                && AppServices.GetService<ThemeManager>() is { } manager)
            {
                manager.AcrylicSource = source;
                manager.AcrylicImage = null;
                SyncThemeEditorFromManager();
            }
        }

        private void ChooseAcrylicImage_OnClick(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a backdrop image",
                Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|All files|*.*"
            };

            if (dialog.ShowDialog(Window.GetWindow(this)) != true || AppServices.GetService<ThemeManager>() is not { } manager)
            {
                return;
            }

            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                // The backdrop is heavily blurred, so a small decode is enough.
                image.DecodePixelWidth = 480;
                image.UriSource = new Uri(dialog.FileName);
                image.EndInit();
                image.Freeze();
                manager.AcrylicImage = image;
            }
            catch (Exception ex) when (ex is NotSupportedException or System.IO.IOException or UnauthorizedAccessException or System.IO.FileFormatException)
            {
                MessageBox.Show($"The image could not be opened. {ex.Message}", "Acrylic Backdrop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            SyncThemeEditorFromManager();
        }

        private void SyncThemeEditorFromManager()
        {
            var manager = AppServices.GetService<ThemeManager>();
            if (manager == null)
            {
                return;
            }

            _syncingThemeControls = true;

            NativeStylesCheckBox.IsChecked = manager.Native;
            SystemColorsCheckBox.IsChecked = manager.SystemColors;
            RoundedButtonsCheckBox.IsChecked = manager.UseRoundedButtons;
            AcrylicOptions.Visibility = manager.Theme == MosaicMosaicThemeMode.Acrylic ? Visibility.Visible : Visibility.Collapsed;
            AcrylicImageItem.Visibility = manager.AcrylicImage is null ? Visibility.Collapsed : Visibility.Visible;
            AcrylicSourceSelector.SelectedIndex = manager.AcrylicImage is null ? (int)manager.AcrylicSource : 2;

            ComboBoxItem? selectedItem = null;

            foreach (var item in MosaicThemeModeSelector.Items)
            {
                if (item is ComboBoxItem comboBoxItem &&
                    string.Equals(comboBoxItem.Tag as string, manager.Theme.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    selectedItem = comboBoxItem;
                    break;
                }
            }

            MosaicThemeModeSelector.SelectedItem = selectedItem;

            _syncingThemeControls = false;
        }

        private static void PersistTheme(MosaicMosaicThemeMode theme)
        {
            if (!AppServices.IsRegistered<AppSettings>())
            {
                return;
            }

            var appSettings = AppServices.GetRequiredService<AppSettings>();
            appSettings.Theme = theme;
        }
    }
}
