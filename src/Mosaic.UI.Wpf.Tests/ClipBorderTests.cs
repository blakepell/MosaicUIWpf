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
using System.Windows.Media;
using System.Windows.Threading;
using Mosaic.UI.Wpf.Controls;
using Xunit;

namespace Mosaic.UI.Wpf.Tests
{
    public class ClipBorderTests
    {
        [Fact]
        public void RepaintingTheBorderDoesNotStopChildLayout()
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var image = new Image { Stretch = Stretch.UniformToFill };
                    var child = new Grid { Children = { image } };
                    var border = new ClipBorder { Width = 40, Height = 40, CornerRadius = new CornerRadius(6), Child = child };
                    var host = new Border { Child = border };
                    var window = new Window
                    {
                        Content = host, Width = 200, Height = 200, Left = -10000, Top = -10000,
                        ShowActivated = false, ShowInTaskbar = false
                    };
                    window.Show();
                    window.UpdateLayout();
                    Assert.Equal(new Size(40, 40), child.Clip.Bounds.Size);

                    // Repaint the border and change its content, together and in separate layout passes.
                    for (var i = 0; i < 6; i++)
                    {
                        border.Background = new SolidColorBrush(Color.FromRgb((byte)i, 0, 0));
                        if (i % 2 == 0)
                        {
                            window.UpdateLayout();
                        }
                        image.Source = new DrawingImage(new GeometryDrawing(Brushes.Red, null,
                            new RectangleGeometry(new Rect(0, 0, 10 + i, 10))));
                        window.UpdateLayout();
                        Assert.All(new FrameworkElement[] { image, child, border, host }, element => Assert.True(element.IsArrangeValid));
                    }

                    border.Width = 60;
                    window.UpdateLayout();
                    Assert.Equal(new Size(60, 40), child.Clip.Bounds.Size);
                    window.Close();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }
    }
}
