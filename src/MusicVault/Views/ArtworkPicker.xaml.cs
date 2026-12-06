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
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Mosaic.UI.Wpf.Controls;

namespace MusicVault;

/// <summary>
/// Shows searchable artwork matches with previews and an explicit save action.
/// </summary>
public partial class ArtworkPicker : UserControl
{
    public ArtworkPicker() => InitializeComponent();

    internal AlbumArtMatch? SelectedArtwork => Matches.SelectedItem as AlbumArtMatch;

    internal async Task LoadAsync(Track track, CancellationToken token)
    {
        try
        {
            var matches = await AlbumArtService.SearchAsync(track.Artist, track.Title, token);
            token.ThrowIfCancellationRequested();
            Matches.ItemsSource = matches;
            SearchStatus.Text = matches.Length == 0
                ? "No artwork found for this song."
                : "Choose a cover to embed in this MP3.";
            if (matches.Length > 0)
            {
                Matches.Focus();
            }
            using var slots = new SemaphoreSlim(4);
            await Task.WhenAll(matches.Select(match => LoadPreviewAsync(match, slots, token)));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
            or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Trace.TraceWarning("Could not look up Music Vault artwork: {0}", ex.Message);
            SearchStatus.Text = "Could not search iTunes for artwork. Try again in a moment.";
        }
    }

    private static async Task LoadPreviewAsync(AlbumArtMatch match, SemaphoreSlim slots, CancellationToken token)
    {
        await slots.WaitAsync(token);
        try
        {
            match.Preview = await AlbumArtService.PreviewAsync(match, token);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or FormatException
            or NotSupportedException or COMException || ex is OperationCanceledException && !token.IsCancellationRequested)
        {
            Trace.TraceWarning("Could not load an artwork preview: {0}", ex.Message);
        }
        finally
        {
            slots.Release();
        }
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        SaveButton.IsEnabled = SelectedArtwork is not null;

    private void Cancel(object sender, RoutedEventArgs e) => ModalDialog.FindHost(this)?.Close(false);

    private void Save(object sender, RoutedEventArgs e)
    {
        if (SelectedArtwork is not null)
        {
            ModalDialog.FindHost(this)?.Close(true);
        }
    }
}
