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
using System.Windows.Media;
using System.Windows.Media.Animation;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Themes;

namespace MusicVault;

public partial class MainWindow
{
    private ResourceDictionary? _palette;
    private NowPlayingArt _ambience = NowPlayingArt.Idle;
    private ArtworkCache.CacheKey? _ambienceKey;
    private CancellationTokenSource? _ambienceRequest;

    private async void InitializeAmbience()
    {
        BackdropGrain.Fill = NowPlayingArt.CreateGrain();
        ApplyAmbience();
        LibraryRecord.Source = await NowPlayingArt.GetRecordAsync();
    }

    /// <summary>
    /// Colors the window from the current track's artwork.
    /// </summary>
    private async Task RefreshAmbienceAsync()
    {
        var track = _vault.CurrentTrack;
        ArtworkCache.CacheKey? key = track is null ? null : new(track);
        if (_ambienceKey == key)
        {
            return;
        }

        _ambienceRequest?.Cancel();
        _ambienceKey = key;
        using var request = new CancellationTokenSource();
        _ambienceRequest = request;
        NowPlayingArt art;
        try
        {
            // The list-sized cover is enough for the colors, and it is usually cached.
            var cover = track is null ? null : await ArtworkCache.GetAsync(track, request.Token);
            art = track is null ? NowPlayingArt.Idle : await Task.Run(() =>
                cover is null ? NowPlayingArt.FromText(track.Artist + track.Album) : NowPlayingArt.FromCover(cover), request.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Music Vault colors could not be read for {0}: {1}", track?.Path, ex.Message);
            art = NowPlayingArt.FromText(track!.Artist + track.Album);
        }
        finally
        {
            if (_ambienceRequest == request)
            {
                _ambienceRequest = null;
            }
        }
        if (!request.IsCancellationRequested)
        {
            _ambience = art;
            ApplyAmbience();
        }
    }

    private void ApplyAmbience()
    {
        var theme = _themeManager.Theme;
        var palette = VaultPalette.Create(theme, _ambience.Accent, key => Application.Current.TryFindResource(key));
        var dictionaries = Shell.Resources.MergedDictionaries;
        // Replace the palette in one step so controls never fall back to the theme's colors between tracks.
        if (_palette is not null && dictionaries.IndexOf(_palette) is >= 0 and var index)
        {
            dictionaries[index] = palette;
        }
        else
        {
            dictionaries.Add(palette);
        }
        _palette = palette;

        var visible = VaultPalette.ShowsArtwork(theme);
        var light = VaultPalette.IsLight(theme);
        Ambience.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        BackdropVignette.Visibility = light ? Visibility.Collapsed : Visibility.Visible;
        if (!visible)
        {
            return;
        }

        BackdropPrevious.Source = BackdropImage.Source;
        BackdropImage.Source = light ? _ambience.CreateLightBackdrop() : _ambience.Backdrop;
        BackdropPrevious.BeginAnimation(OpacityProperty, SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(1100)) { EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } }
            : new DoubleAnimation(0, TimeSpan.Zero));
    }
}
