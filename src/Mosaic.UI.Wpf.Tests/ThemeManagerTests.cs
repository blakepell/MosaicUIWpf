/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Mosaic.UI.Wpf.Themes;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Mosaic.UI.Wpf.Tests
{
    /// <summary>
    /// Tests for <see cref="ThemeManager"/> theme composition. These run on a manually created STA thread,
    /// matching the pattern used by the other WPF tests in this project.
    /// </summary>
    public class ThemeManagerTests
    {
        private static void RunSta(Action action)
        {
            Exception? failure = null;

            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static ThemeManager CreateManager(MosaicThemeMode theme)
        {
            var manager = new ThemeManager();
            manager.BeginInit();
            manager.Theme = theme;
            manager.Native = true;
            manager.EndInit();
            return manager;
        }

        [Theory]
        [InlineData(MosaicThemeMode.Light)]
        [InlineData(MosaicThemeMode.Dark)]
        [InlineData(MosaicThemeMode.Blue)]
        [InlineData(MosaicThemeMode.HighContrast)]
        [InlineData(MosaicThemeMode.Black)]
        [InlineData(MosaicThemeMode.Blackest)]
        public void Every_Theme_Loads_With_Native_Styles(MosaicThemeMode theme)
        {
            RunSta(() =>
            {
                var manager = CreateManager(theme);

                Assert.IsType<SolidColorBrush>(manager[MosaicTheme.WindowBackgroundBrush]);
                Assert.IsType<SolidColorBrush>(manager[MosaicTheme.ControlTextBackgroundBrush]);
                Assert.NotNull(manager[typeof(System.Windows.Controls.TextBox)]);
            });
        }

        [Fact]
        public void Rounded_Buttons_Update_Existing_Controls_And_Respect_The_Active_Theme()
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Light);
                var button = new Button { Content = "OK" };
                var accent = new Controls.AccentButton { Content = "Apply" };
                var split = new Controls.SplitButton { Content = "More" };
                var panel = new StackPanel { Children = { button, accent, split } };
                panel.Resources.MergedDictionaries.Add(manager);

                Assert.Equal(new CornerRadius(0), GetBorder(button, "border").CornerRadius);
                Assert.IsType<SolidColorBrush>(button.Background);

                manager.UseRoundedButtons = true;

                var border = GetBorder(button, "border");
                Assert.Equal(new CornerRadius(3), border.CornerRadius);
                Assert.Equal(new Thickness(1), border.BorderThickness);
                var lightBackground = Assert.IsType<LinearGradientBrush>(border.Background).GradientStops[0].Color;
                Assert.Equal(new CornerRadius(3), GetBorder(accent, "PART_Root").CornerRadius);
                Assert.Equal(new CornerRadius(3), GetBorder(split, "PART_Root").CornerRadius);
                Assert.IsType<LinearGradientBrush>(split.Background);

                foreach (var theme in new[] { MosaicThemeMode.Dark, MosaicThemeMode.Black, MosaicThemeMode.Blackest, MosaicThemeMode.Blue })
                {
                    manager.Theme = theme;
                    border = GetBorder(button, "border");
                    Assert.Equal(new CornerRadius(3), border.CornerRadius);
                    Assert.NotEqual(lightBackground, Assert.IsType<LinearGradientBrush>(border.Background).GradientStops[0].Color);
                }

                button.IsEnabled = false;
                Assert.IsType<LinearGradientBrush>(GetBorder(button, "border").Background);
                button.IsEnabled = true;

                manager.Theme = MosaicThemeMode.HighContrast;
                border = GetBorder(button, "border");
                Assert.Equal(new CornerRadius(3), border.CornerRadius);
                Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(border.Background).Color);

                manager.Theme = MosaicThemeMode.Light;
                manager.UseRoundedButtons = false;
                border = GetBorder(button, "border");
                Assert.Equal(new CornerRadius(0), border.CornerRadius);
                Assert.Equal(new Thickness(0.8), border.BorderThickness);
                Assert.IsType<SolidColorBrush>(border.Background);
            });
        }

        private static Border GetBorder(Control control, string name)
        {
            control.ApplyTemplate();
            return Assert.IsType<Border>(control.Template.FindName(name, control));
        }

        [Theory]
        [InlineData(MosaicThemeMode.Dark, "#44474D", "#3F4247", "#232325", "#00203B", "#00325E", "#383A3F", "#37393D", "#2D2F32")]
        [InlineData(MosaicThemeMode.Black, "#44474D", "#3F4247", "#232325", "#00203B", "#00325E", "#383A3F", "#37393D", "#2D2F32")]
        [InlineData(MosaicThemeMode.Blackest, "#272A31", "#21242A", "#484C54", "#006CB7", "#007FD1", "#191B21", "#17191E", "#3C4048")]
        public void Rounded_Dark_Palettes_Use_The_Reference_Fills_And_Borders(
            MosaicThemeMode theme, string restingTop, string restingBottom, string restingBorder,
            string hoverBorder, string pressedBorder, string disabledTop, string disabledBottom, string disabledBorder)
        {
            RunSta(() =>
            {
                var manager = CreateManager(theme);
                manager.UseRoundedButtons = true;

                AssertState("Static", restingTop, restingBottom, restingBorder);
                AssertState("MouseOver", "#004986", "#00437B", hoverBorder);
                AssertState("Pressed", "#00579B", "#005AA0", pressedBorder);
                AssertState("Disabled", disabledTop, disabledBottom, disabledBorder);
                Assert.Same(manager["Button.Pressed.Background"], manager["SplitButton.Open.Background"]);
                Assert.Same(manager["Button.Pressed.Border"], manager["SplitButton.Open.Border"]);

                void AssertState(string state, string top, string bottom, string border)
                {
                    var fill = Assert.IsType<LinearGradientBrush>(manager[$"Button.{state}.Background"]);
                    Assert.Equal((Color)ColorConverter.ConvertFromString(top), fill.GradientStops[0].Color);
                    Assert.Equal((Color)ColorConverter.ConvertFromString(bottom), fill.GradientStops[1].Color);
                    Assert.Equal((Color)ColorConverter.ConvertFromString(border),
                        Assert.IsType<SolidColorBrush>(manager[$"Button.{state}.Border"]).Color);
                }
            });
        }

        [Fact]
        public void Black_Theme_Uses_Black_Window_And_Text_Surfaces()
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Black);

                Assert.Equal(Colors.Black, (Color)manager[MosaicTheme.WindowBackgroundColor]);
                Assert.Equal(Colors.Black, (Color)manager[MosaicTheme.ControlTextBackgroundColor]);
                Assert.Equal(Colors.Black, (Color)manager[SystemColors.WindowColorKey]);
            });
        }

        [Fact]
        public void Black_Theme_Defines_Every_Key_The_Dark_Theme_Defines()
        {
            RunSta(() =>
            {
                var dark = new ResourceDictionary { Source = new Uri("pack://application:,,,/Mosaic.UI.Wpf;component/Themes/Dark/Dark.xaml") };
                var black = new ResourceDictionary { Source = new Uri("pack://application:,,,/Mosaic.UI.Wpf;component/Themes/Black/Black.xaml") };
                var darkSystem = new ResourceDictionary { Source = new Uri("pack://application:,,,/Mosaic.UI.Wpf;component/Themes/Dark/SystemColors.xaml") };
                var blackSystem = new ResourceDictionary { Source = new Uri("pack://application:,,,/Mosaic.UI.Wpf;component/Themes/Black/SystemColors.xaml") };

                Assert.Empty(dark.Keys.Cast<object>().Where(key => !black.Contains(key)));
                Assert.Empty(darkSystem.Keys.Cast<object>().Where(key => !blackSystem.Contains(key)));
            });
        }

        private static BitmapSource CreateImage(Color color)
        {
            var pixels = Enumerable.Range(0, 32 * 16).SelectMany(_ => new[] { color.B, color.G, color.R, (byte)255 }).ToArray();
            var image = BitmapSource.Create(32, 16, 96, 96, PixelFormats.Bgra32, null, pixels, 32 * 4);
            image.Freeze();
            return image;
        }

        private static byte[] GetPixels(object brush)
        {
            var image = Assert.IsAssignableFrom<BitmapSource>(Assert.IsType<ImageBrush>(brush).ImageSource);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            return pixels;
        }

        [Theory]
        [InlineData("#FFFFFF")]
        [InlineData("#FFE000")]
        [InlineData("#2060FF")]
        [InlineData("#000000")]
        public void Acrylic_Stays_Dark_Enough_For_White_Text_Over_Any_Image(string color)
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Light);
                manager.AcrylicImage = CreateImage((Color)ColorConverter.ConvertFromString(color));
                manager.Theme = MosaicThemeMode.Acrylic;

                foreach (var key in new[] { MosaicTheme.WindowBackgroundBrush, MosaicTheme.PopupBackgroundBrush, MosaicTheme.PopupControlBackgroundBrush, MosaicTheme.PopupTextBackgroundBrush })
                {
                    var pixels = GetPixels(manager[key]);
                    for (int i = 0; i < pixels.Length; i += 4 * 97)
                    {
                        AssertReadable(Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]));
                    }
                }

                AssertReadable((Color)manager[MosaicTheme.AccentColor]);
                AssertReadable((Color)manager[MosaicTheme.SelectionBackgroundColor]);

                static void AssertReadable(Color background) =>
                    Assert.True(1.05 / (AcrylicBackdrop.RelativeLuminance(background) + 0.05) >= 4.5, background.ToString());
            });
        }

        [Fact]
        public void Acrylic_Follows_Its_Image_And_Leaves_Nothing_Behind()
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Dark);
                var darkAccent = manager[MosaicTheme.AccentColor];
                manager.AcrylicImage = CreateImage(Colors.Red);
                Assert.IsType<SolidColorBrush>(manager[MosaicTheme.WindowBackgroundBrush]);

                manager.Theme = MosaicThemeMode.Acrylic;
                var red = (Color)manager[MosaicTheme.AccentColor];
                Assert.True(red.R > red.B);

                manager.AcrylicImage = CreateImage(Colors.Blue);
                var blue = (Color)manager[MosaicTheme.AccentColor];
                Assert.True(blue.B > blue.R);

                // Neither source depends on a readable wallpaper.
                manager.AcrylicImage = null;
                Assert.IsType<ImageBrush>(manager[MosaicTheme.WindowBackgroundBrush]);
                manager.AcrylicSource = AcrylicBackdropSource.SystemAccent;
                Assert.IsType<ImageBrush>(manager[MosaicTheme.WindowBackgroundBrush]);

                manager.Theme = MosaicThemeMode.Dark;
                Assert.IsType<SolidColorBrush>(manager[MosaicTheme.WindowBackgroundBrush]);
                Assert.Equal(darkAccent, manager[MosaicTheme.AccentColor]);
                Assert.False(manager.Contains(MosaicTheme.WindowTitleBarBackgroundBrush));
            });
        }

        [Fact]
        public void Acrylic_Controls_Are_Translucent_And_Popups_Are_Opaque()
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Acrylic);

                foreach (var key in new object[] { MosaicTheme.ControlBackgroundBrush, MosaicTheme.ControlTextBackgroundBrush, SystemColors.WindowBrushKey, "Button.Static.Background" })
                {
                    var host = new Border();
                    host.Resources.MergedDictionaries.Add(manager);
                    host.SetResourceReference(Border.BackgroundProperty, key);
                    Assert.InRange(Assert.IsType<SolidColorBrush>(host.Background).Color.A, (byte)1, (byte)200);
                    host.Resources.MergedDictionaries.Clear();
                }

                foreach (var key in new object[] { "Menu.Popup.Background", "ToolBarSubMenuBackground", MosaicTheme.RibbonPopupBackgroundBrush })
                {
                    Assert.Same(manager[MosaicTheme.PopupBackgroundBrush], manager[key]);
                }
            });
        }

        [Theory]
        [InlineData(MosaicThemeMode.Light)]
        [InlineData(MosaicThemeMode.Dark)]
        [InlineData(MosaicThemeMode.Blue)]
        [InlineData(MosaicThemeMode.HighContrast)]
        [InlineData(MosaicThemeMode.Black)]
        [InlineData(MosaicThemeMode.Blackest)]
        public void Surface_And_Popup_Brushes_Match_The_Original_Brushes_In_Opaque_Themes(MosaicThemeMode theme)
        {
            RunSta(() =>
            {
                var host = new Border();
                host.Resources.MergedDictionaries.Add(CreateManager(theme));

                Assert.Equal(Resolve(MosaicTheme.WindowBackgroundBrush), Resolve(MosaicTheme.SurfaceBackgroundBrush));
                Assert.Equal(Resolve(MosaicTheme.WindowBackgroundBrush), Resolve(MosaicTheme.PopupBackgroundBrush));
                Assert.Equal(Resolve(MosaicTheme.ControlBackgroundBrush), Resolve(MosaicTheme.PopupControlBackgroundBrush));
                Assert.Equal(Resolve(MosaicTheme.ControlTextBackgroundBrush), Resolve(MosaicTheme.PopupTextBackgroundBrush));
                Assert.Equal(1.0, host.FindResource(MosaicTheme.SurfaceOpacity));

                Color Resolve(object key)
                {
                    host.SetResourceReference(Border.BackgroundProperty, key);
                    return Assert.IsType<SolidColorBrush>(host.Background).Color;
                }
            });
        }

        [Fact]
        public void Title_Bar_Uses_The_Window_Brush_Unless_The_Theme_Defines_Its_Own()
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Dark);
                var titleBar = new Controls.WindowTitleBar();
                titleBar.Resources.MergedDictionaries.Add(manager);
                var grid = Assert.IsType<Grid>(titleBar.Content);

                titleBar.Resources[MosaicTheme.WindowBackgroundBrush] = Brushes.Green;
                Assert.Equal(Colors.Green, Assert.IsType<SolidColorBrush>(grid.Background).Color);

                manager.Theme = MosaicThemeMode.Acrylic;
                Assert.Equal(Color.FromArgb(0x1F, 0, 0, 0), Assert.IsType<SolidColorBrush>(grid.Background).Color);

                manager.Theme = MosaicThemeMode.Dark;
                Assert.Equal(Colors.Green, Assert.IsType<SolidColorBrush>(grid.Background).Color);
            });
        }

        [Fact]
        public void CycleTheme_Visits_Every_Theme()
        {
            RunSta(() =>
            {
                var manager = CreateManager(MosaicThemeMode.Light);
                var visited = new List<MosaicThemeMode>();

                for (int i = 0; i < Enum.GetValues<MosaicThemeMode>().Length; i++)
                {
                    manager.CycleTheme();
                    visited.Add(manager.Theme);
                }

                Assert.Equal(
                    new[] { MosaicThemeMode.Dark, MosaicThemeMode.Black, MosaicThemeMode.Blackest, MosaicThemeMode.Acrylic, MosaicThemeMode.Blue, MosaicThemeMode.HighContrast, MosaicThemeMode.Light },
                    visited);
            });
        }
    }
}
