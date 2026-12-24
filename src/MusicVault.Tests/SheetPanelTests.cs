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

public class SheetPanelTests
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
                var panel = new SheetPanel(store);
                var dispatcher = Dispatcher.CurrentDispatcher;
                dispatcher.InvokeAsync(async () =>
                {
                    try
                    {
                        await store.InitializeAsync(default);
                        var id = await store.SaveSheetAsync(new Sheet(0, "Unrelated", "", "C", SheetFormat.Auto), []);
                        var track = new Track(1, "demo.mp3", 0, "New song", "Artist", "", "", 0, 0, 0, false, false);
                        await panel.OpenAsync(track, null);
                        Assert.Equal(Visibility.Visible, panel.Editor.Visibility);
                        Assert.Equal("New sheet", panel.Heading.Text);
                        Assert.Equal(track.Title, panel.SongTitle.Text);
                        Assert.Equal(track.Artist, panel.Artist.Text);
                        Assert.Same(track, panel.Linked.SelectedItem);
                        Assert.Empty(panel.Source.Text);
                        Assert.Equal(Visibility.Visible, panel.LinkExisting.Visibility);
                        panel.LinkExisting.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        Assert.Equal(Visibility.Collapsed, panel.Editor.Visibility);
                        Assert.Null(panel.Sheets.SelectedItem);
                        Assert.False(panel.LinkButton.IsEnabled);
                        Assert.Contains(track.Title, panel.Welcome.Text);
                        await panel.OpenAsync(track with { Artist = "" }, null);
                        Assert.Equal(Visibility.Collapsed, panel.Editor.Visibility);
                        await panel.OpenAsync(null, id);
                        Assert.Equal("Unrelated", panel.Heading.Text);
                        var shown = panel.Reader.Document;
                        await panel.EnsureOpenedAsync();
                        Assert.Same(shown, panel.Reader.Document);
                        var list = panel.Sheets.ItemsSource;
                        panel.Sheets.SelectedIndex = -1;
                        panel.Sheets.SelectedIndex = 0;
                        while (!panel.Workspace.IsEnabled) await Dispatcher.Yield(DispatcherPriority.Background);
                        Assert.Same(list, panel.Sheets.ItemsSource);
                        Assert.Equal(Visibility.Collapsed, panel.Editor.Visibility);

                        panel.Workspace.Measure(new Size(1000, 600));
                        panel.Workspace.Arrange(new Rect(0, 0, 1000, 600));
                        panel.Workspace.UpdateLayout();
                        var row = panel.Sheets.ItemContainerGenerator.ContainerFromIndex(0);
                        Assert.NotNull(row);
                        DoubleClick(panel.Sheets, panel.Sheets);
                        Assert.Equal(Visibility.Collapsed, panel.Editor.Visibility);
                        DoubleClick(panel.Sheets, row);
                        while (!panel.Workspace.IsEnabled) await Dispatcher.Yield(DispatcherPriority.Background);
                        Assert.Equal(Visibility.Visible, panel.Editor.Visibility);
                        Assert.Equal("Edit sheet", panel.Heading.Text);
                        Assert.Equal("Unrelated", panel.SongTitle.Text);
                    }
                    catch (Exception ex) { completion.TrySetException(ex); }
                    finally { dispatcher.InvokeShutdown(); }
                });
                var viewer = panel.Reader;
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
