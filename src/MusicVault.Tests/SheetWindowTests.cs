/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using MusicVault.Chords;
using Xunit;

namespace MusicVault.Tests;

public class SheetWindowTests
{
    [Fact]
    public async Task ViewerLoadsAndPaginatesWithAppResources()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application();
                foreach (var resource in new[] { "Views/VaultStyles.xaml", "Chords/ChordSheetViewer.xaml" })
                {
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("/MusicVault;component/" + resource, UriKind.Relative)
                    });
                }
                var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");
                var store = new CatalogStore(file);
                var window = new SheetWindow(store);
                var dispatcher = Dispatcher.CurrentDispatcher;
                dispatcher.InvokeAsync(async () =>
                {
                    try
                    {
                        await store.InitializeAsync(default);
                        var id = await store.SaveSheetAsync(new Sheet(0, "Unrelated", "", "C", SheetFormat.Auto), []);
                        var track = new Track(1, "demo.mp3", 0, "New song", "Artist", "", "", 0, 0, 0, false, false);
                        await window.OpenAsync(track, null);
                        Assert.Equal(Visibility.Visible, window.Editor.Visibility);
                        Assert.Equal("New sheet", window.Heading.Text);
                        Assert.Equal(track.Title, window.SongTitle.Text);
                        Assert.Equal(track.Artist, window.Artist.Text);
                        Assert.Same(track, window.Linked.SelectedItem);
                        Assert.Empty(window.Source.Text);
                        Assert.Equal(Visibility.Visible, window.LinkExisting.Visibility);
                        window.LinkExisting.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        Assert.Equal(Visibility.Collapsed, window.Editor.Visibility);
                        Assert.Null(window.Sheets.SelectedItem);
                        Assert.False(window.LinkButton.IsEnabled);
                        Assert.Contains(track.Title, window.Welcome.Text);
                        await window.OpenAsync(track with { Artist = "" }, null);
                        Assert.Equal(Visibility.Collapsed, window.Editor.Visibility);
                        await window.OpenAsync(null, id);
                        Assert.Equal("Unrelated", window.Heading.Text);
                        var list = window.Sheets.ItemsSource;
                        window.Sheets.SelectedIndex = -1;
                        window.Sheets.SelectedIndex = 0;
                        while (!window.Workspace.IsEnabled) await Dispatcher.Yield(DispatcherPriority.Background);
                        Assert.Same(list, window.Sheets.ItemsSource);
                        Assert.Equal(Visibility.Collapsed, window.Editor.Visibility);

                        window.Workspace.Measure(new Size(1000, 600));
                        window.Workspace.Arrange(new Rect(0, 0, 1000, 600));
                        window.Workspace.UpdateLayout();
                        var row = window.Sheets.ItemContainerGenerator.ContainerFromIndex(0);
                        Assert.NotNull(row);
                        DoubleClick(window.Sheets, window.Sheets);
                        Assert.Equal(Visibility.Collapsed, window.Editor.Visibility);
                        DoubleClick(window.Sheets, row);
                        while (!window.Workspace.IsEnabled) await Dispatcher.Yield(DispatcherPriority.Background);
                        Assert.Equal(Visibility.Visible, window.Editor.Visibility);
                        Assert.Equal("Edit sheet", window.Heading.Text);
                        Assert.Equal("Unrelated", window.SongTitle.Text);
                    }
                    catch (Exception ex) { completion.TrySetException(ex); }
                    finally { dispatcher.InvokeShutdown(); }
                });
                var viewer = window.Reader;
                viewer.Document = ChordDocument.Parse(string.Join("\n", Enumerable.Repeat("C   G\nSome lyrics", 60)));
                viewer.SideBySide = true;
                viewer.Measure(new Size(530, 240));
                viewer.Arrange(new Rect(0, 0, 530, 240));
                viewer.UpdateLayout();
                Assert.Contains("–", viewer.PageLabel);
                Assert.True(viewer.NextPage.CanExecute(null));
                viewer.NextPage.Execute(null);
                Assert.True(viewer.PreviousPage.CanExecute(null));
                viewer.RaiseKey.Execute(null);
                Assert.Equal(1, viewer.Semitones);
                viewer.SideBySide = false;
                Assert.Empty(viewer.PageLabel);
                Dispatcher.Run();
                Microsoft.Data.Sqlite.SqliteConnection.ClearPool(new Microsoft.Data.Sqlite.SqliteConnection(
                    new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                    {
                        DataSource = file, ForeignKeys = true, DefaultTimeout = 5
                    }.ToString()));
                File.Delete(file);
                completion.TrySetResult();
            }
            catch (Exception ex) { completion.TrySetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    private static void DoubleClick(System.Windows.Controls.Control list, object source) => list.RaiseEvent(
        new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = System.Windows.Controls.Control.MouseDoubleClickEvent, Source = source
        });
}
