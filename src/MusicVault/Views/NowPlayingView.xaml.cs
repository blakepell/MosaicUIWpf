/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MusicVault;

/// <summary>
/// A full-window player whose cover zooms out of, and back into, the artwork that opened it.
/// </summary>
public partial class NowPlayingView : UserControl
{
    // Record measurements are fractions of the cover's side.
    private const double DiscSize = 0.94;
    private const double DiscPlaying = 0.5;
    private const double DiscPaused = 0.24;
    private const double RecordWidth = 0.5 + DiscPlaying + DiscSize / 2;

    private VaultViewModel? _vault;
    private INotifyCollectionChanged? _queue;
    private FrameworkElement? _source;
    private IInputElement? _previousFocus;
    private CancellationTokenSource? _artRequest;
    private ArtworkCache.CacheKey? _artKey;
    private bool _hasArt;
    private long? _trackId;
    private AnimationClock? _spinClock;
    private AnimationClock? _driftClock;
    private bool _upNextPending;
    private int _upNextLimit;
    private double _side;
    private int _generation;
    private bool _isOpen;

    /// <summary>
    /// Occurs when the user toggles the current track's favorite state. The sender is the favorite control.
    /// </summary>
    public event EventHandler? FavoriteToggled;

    /// <summary>
    /// Occurs when the user requests chord sheets for the current track. The sender is the button.
    /// </summary>
    public event RoutedEventHandler? SheetsRequested;

    public NowPlayingView()
    {
        InitializeComponent();
        SetAccent(Colors.White);
        Grain.Fill = NowPlayingArt.CreateGrain();
    }

    /// <summary>
    /// Gets a value that indicates whether the user is dragging the playback position.
    /// </summary>
    internal bool IsSeeking => Seek.IsSeeking;

    /// <summary>
    /// Opens the screen, zooming from the specified artwork.
    /// </summary>
    internal void Open(Image source)
    {
        if (_isOpen || DataContext is not VaultViewModel vault)
        {
            return;
        }

        _isOpen = true;
        _generation++;
        _vault = vault;
        _source = source;
        _previousFocus = Keyboard.FocusedElement;
        // An interrupted close leaves the old subscriptions in place.
        vault.PropertyChanged -= VaultChanged;
        vault.PropertyChanged += VaultChanged;
        WatchQueue();
        vault.IsNowPlayingOpen = true;

        if (_artKey != KeyFor(vault.CurrentTrack) || !_hasArt)
        {
            // Zoom the small cover while the full-size one loads.
            SetCover(source.Source as BitmapSource);
            CoverPrevious.Source = null;
        }
        _trackId = vault.CurrentTrack?.Id;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        // The first layout pass sets the sizes that the title depends on.
        UpdateLayout();
        FitTitle();
        RefreshUpNext();
        UpdateLayout();
        StartClocks();
        _ = LoadArtAsync();
        _ = LoadDiscAsync();

        var start = SourceBounds();
        MoveSleeve(start, animate: false);
        Sleeve.BeginAnimation(OpacityProperty, null);
        Animate(SleeveScale, ScaleTransform.ScaleXProperty, 1, 520);
        Animate(SleeveScale, ScaleTransform.ScaleYProperty, 1, 520);
        Animate(SleeveMove, TranslateTransform.XProperty, 0, 520);
        Animate(SleeveMove, TranslateTransform.YProperty, 0, 520);
        Animate(Backdrop, OpacityProperty, 1, 340);
        Animate(TopBar, OpacityProperty, 1, 300, delay: 220);
        Set(DetailsSlide, TranslateTransform.XProperty, 36);
        Animate(Details, OpacityProperty, 1, 380, delay: 200);
        Animate(DetailsSlide, TranslateTransform.XProperty, 0, 520, delay: 200);
        Set(DiscSlide, TranslateTransform.XProperty, 0);
        Animate(Disc, OpacityProperty, 1, 120, delay: 420);
        SlideDisc(delay: 440);

        PlayPause.Focus();
    }

    /// <summary>
    /// Closes the screen and returns the cover to the artwork that opened it.
    /// </summary>
    internal void Close()
    {
        if (!_isOpen || _vault is null)
        {
            return;
        }

        _isOpen = false;
        var generation = ++_generation;
        _vault.IsNowPlayingOpen = false;
        IsHitTestVisible = false;
        // Restore focus now so that keys pressed during the animation reach the library.
        if (_previousFocus is UIElement { IsVisible: true } previous)
        {
            previous.Focus();
        }
        else
        {
            Keyboard.ClearFocus();
        }

        Animate(TopBar, OpacityProperty, 0, 120);
        Animate(Details, OpacityProperty, 0, 160);
        Animate(DetailsSlide, TranslateTransform.XProperty, 24, 200);
        Animate(Disc, OpacityProperty, 0, 150);
        Animate(DiscSlide, TranslateTransform.XProperty, 0, 180);
        var end = SourceBounds();
        MoveSleeve(end, animate: true);
        if (end is null)
        {
            Animate(Sleeve, OpacityProperty, 0, 240);
        }
        Animate(Backdrop, OpacityProperty, 0, 380, completed: () =>
        {
            if (generation == _generation)
            {
                FinishClose();
            }
        });
    }

    /// <summary>
    /// Updates the chord sheet button for the current track.
    /// </summary>
    internal void SetSheetAction(ImageSource icon, string label, bool enabled)
    {
        SheetsIcon.Source = icon;
        SheetsButton.ToolTip = label;
        SheetsButton.IsEnabled = enabled;
    }

    private void FinishClose()
    {
        Visibility = Visibility.Collapsed;
        _spinClock?.Controller?.Remove();
        _driftClock?.Controller?.Remove();
        _spinClock = _driftClock = null;
        _artRequest?.Cancel();
        if (_vault is not null)
        {
            _vault.PropertyChanged -= VaultChanged;
        }
        if (_queue is not null)
        {
            _queue.CollectionChanged -= QueueChanged;
            _queue = null;
        }
        UpNextList.ItemsSource = null;
        _source = null;
        _previousFocus = null;
    }

    private void VaultChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(VaultViewModel.CurrentTrack):
                ShowTrack();
                RequestUpNext();
                break;
            case nameof(VaultViewModel.Queue):
                WatchQueue();
                RequestUpNext();
                break;
            case nameof(VaultViewModel.Shuffle):
            case nameof(VaultViewModel.Repeat):
                RequestUpNext();
                break;
            case nameof(VaultViewModel.IsPlaying) when _isOpen:
                UpdateClocks();
                SlideDisc();
                break;
        }
    }

    private void ShowTrack()
    {
        if (_vault!.CurrentTrack?.Id != _trackId)
        {
            _trackId = _vault.CurrentTrack?.Id;
            FitTitle();
            Set(Titles, OpacityProperty, 0);
            Set(TitlesSlide, TranslateTransform.YProperty, 14);
            Animate(Titles, OpacityProperty, 1, 420);
            Animate(TitlesSlide, TranslateTransform.YProperty, 0, 420);
        }
        _ = LoadArtAsync();
    }

    #region Artwork

    private static ArtworkCache.CacheKey? KeyFor(Track? track) => track is null ? null : new(track);

    private async Task LoadArtAsync()
    {
        var track = _vault?.CurrentTrack;
        var key = KeyFor(track);
        if (_hasArt && _artKey == key)
        {
            return;
        }

        _artRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _artRequest = request;
        _artKey = key;
        _hasArt = true;
        NowPlayingArt art;
        try
        {
            art = await Task.Run(() => track is null ? NowPlayingArt.Idle : NowPlayingArt.Load(track), request.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Music Vault artwork could not be loaded for {0}: {1}", track?.Path, ex.Message);
            art = NowPlayingArt.FromText(track!.Artist + track.Album);
        }
        finally
        {
            if (_artRequest == request)
            {
                _artRequest = null;
            }
            // Closing or changing tracks abandons this image, so the next visit must load it.
            if (request.IsCancellationRequested && _artKey == key)
            {
                _hasArt = false;
            }
        }
        if (!request.IsCancellationRequested)
        {
            ShowArt(art);
        }
    }

    private void ShowArt(NowPlayingArt art)
    {
        CoverPrevious.Source = CoverImage.Source;
        CoverPrevious.Stretch = CoverImage.Stretch;
        Set(CoverPrevious, OpacityProperty, 1);
        SetCover(art.Cover);
        Placeholder.Visibility = art.Cover is null ? Visibility.Visible : Visibility.Collapsed;
        Animate(CoverPrevious, OpacityProperty, 0, 450);

        BackdropPrevious.Source = BackdropImage.Source;
        Set(BackdropPrevious, OpacityProperty, 1);
        BackdropImage.Source = art.Backdrop;
        Animate(BackdropPrevious, OpacityProperty, 0, 1100);

        if (art.Cover is null)
        {
            LabelArt.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "ArtAccent");
        }
        else
        {
            LabelArt.Fill = new ImageBrush(art.Cover) { Stretch = Stretch.UniformToFill };
        }
        SetAccent(art.Accent);
    }

    private void SetAccent(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Resources["ArtAccent"] = brush;
    }

    private void SetCover(BitmapSource? cover)
    {
        CoverImage.Source = cover;
        // Fill the sleeve with covers that are nearly square, and show others whole over the blurred backdrop.
        var ratio = cover is null ? 1 : (double)cover.PixelWidth / cover.PixelHeight;
        CoverImage.Stretch = ratio is > 0.92 and < 1.09 ? Stretch.UniformToFill : Stretch.Uniform;
        Placeholder.Visibility = Visibility.Collapsed;
    }

    private async Task LoadDiscAsync()
    {
        if (DiscImage.Source is null)
        {
            DiscImage.Source = await NowPlayingArt.GetRecordAsync();
        }
    }

    #endregion

    #region Up next

    private void WatchQueue()
    {
        if (_queue is not null)
        {
            _queue.CollectionChanged -= QueueChanged;
        }
        _queue = _vault!.Queue;
        _queue.CollectionChanged += QueueChanged;
    }

    private void QueueChanged(object? sender, NotifyCollectionChangedEventArgs e) => RequestUpNext();

    private void RequestUpNext()
    {
        if (_upNextPending)
        {
            return;
        }

        // The view model finishes updating its shuffle order after it raises the change notifications.
        _upNextPending = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            _upNextPending = false;
            if (_isOpen)
            {
                RefreshUpNext();
            }
        }, DispatcherPriority.DataBind);
    }

    private void RefreshUpNext()
    {
        if (_vault is null)
        {
            return;
        }

        var items = _upNextLimit > 0 ? _vault.GetUpNext(_upNextLimit) : [];
        if (UpNextList.ItemsSource is not QueueItem[] shown || !shown.SequenceEqual(items))
        {
            UpNextList.ItemsSource = items;
        }
        UpNext.Visibility = items.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

    #region Layout and animation

    private void ViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width, height = e.NewSize.Height;
        var padding = Math.Clamp(width * 0.055, 40, 130);
        var gap = Math.Clamp(width * 0.035, 28, 72);
        var details = Math.Clamp(width * 0.35, 330, 640);
        _side = Math.Clamp(Math.Min((width - padding * 2 - gap - details) / RecordWidth, height - 150), 160, 860);

        Record.Width = _side * RecordWidth;
        Sleeve.Width = Sleeve.Height = _side;
        Disc.Width = Disc.Height = _side * DiscSize;
        Disc.Margin = new Thickness(_side * (1 - DiscSize) / 2, 0, 0, 0);
        DiscLabel.Width = DiscLabel.Height = _side * DiscSize * 0.36;
        Placeholder.FontSize = _side * 0.36;
        GapColumn.Width = new GridLength(gap);
        Details.Width = details;
        Spectrum.Height = height * 0.24;
        FitTitle();
        // The title and controls need about 420 units. Fill the rest with upcoming songs.
        _upNextLimit = (int)Math.Clamp((height - 520) / 52, 0, 5);
        RefreshUpNext();
        if (_isOpen)
        {
            // Follow the new size without replaying the opening animation.
            Set(DiscSlide, TranslateTransform.XProperty, DiscOffset);
        }
    }

    private void FitTitle()
    {
        var length = _vault?.CurrentTrack?.Title.Length ?? 0;
        var size = Math.Clamp(Details.Width * (length > 48 ? 0.062 : length > 22 ? 0.076 : 0.096), 24, 60);
        SongTitle.FontSize = size;
        SongTitle.LineHeight = size * 1.16;
        SongTitle.MaxHeight = SongTitle.LineHeight * 3 + 1;
        ArtistName.FontSize = Math.Clamp(Details.Width * 0.044, 17, 27);
    }

    private double DiscOffset => _side * (_vault?.IsPlaying == true ? DiscPlaying : DiscPaused);

    private void SlideDisc(double delay = 0) =>
        Animate(DiscSlide, TranslateTransform.XProperty, DiscOffset, 900, delay);

    /// <summary>
    /// Returns the opening artwork's bounds in this view, or <see langword="null" /> when it isn't on screen.
    /// </summary>
    private Rect? SourceBounds()
    {
        if (_source is not { IsVisible: true } source)
        {
            return null;
        }

        // An image without a source has no size, so use the frame around its placeholder.
        for (var element = source; element is not null; element = VisualTreeHelper.GetParent(element) as FrameworkElement)
        {
            if (element is { ActualWidth: > 8, ActualHeight: > 8 })
            {
                return element.TransformToVisual(this).TransformBounds(new Rect(element.RenderSize));
            }
        }
        return null;
    }

    private void MoveSleeve(Rect? target, bool animate)
    {
        double scale = 0.94, x = _side * 0.03, y = _side * 0.03;
        if (target is { } bounds)
        {
            var home = Sleeve.TranslatePoint(new Point(), Record);
            home = Record.TranslatePoint(new Point(home.X - SleeveMove.X, home.Y - SleeveMove.Y), this);
            scale = Math.Min(bounds.Width, bounds.Height) / _side;
            x = bounds.X + (bounds.Width - _side * scale) / 2 - home.X;
            y = bounds.Y + (bounds.Height - _side * scale) / 2 - home.Y;
        }

        foreach (var (transform, property, value) in new (Animatable, DependencyProperty, double)[]
                 {
                     (SleeveScale, ScaleTransform.ScaleXProperty, scale), (SleeveScale, ScaleTransform.ScaleYProperty, scale),
                     (SleeveMove, TranslateTransform.XProperty, x), (SleeveMove, TranslateTransform.YProperty, y)
                 })
        {
            if (animate)
            {
                Animate(transform, property, value, 380);
            }
            else
            {
                Set(transform, property, value);
            }
        }
    }

    private void StartClocks()
    {
        if (_spinClock is null && SystemParameters.ClientAreaAnimation)
        {
            var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(8)) { RepeatBehavior = RepeatBehavior.Forever };
            _spinClock = spin.CreateClock();
            Spin.ApplyAnimationClock(RotateTransform.AngleProperty, _spinClock);
            var drift = new DoubleAnimation(-60, 60, TimeSpan.FromSeconds(26))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Timeline.SetDesiredFrameRate(drift, 30);
            _driftClock = drift.CreateClock();
            Drift.ApplyAnimationClock(TranslateTransform.XProperty, _driftClock);
            Drift.ApplyAnimationClock(TranslateTransform.YProperty, _driftClock);
        }
        UpdateClocks();
    }

    private void UpdateClocks()
    {
        foreach (var controller in new[] { _spinClock?.Controller, _driftClock?.Controller })
        {
            if (_vault?.IsPlaying == true)
            {
                controller?.Resume();
            }
            else
            {
                controller?.Pause();
            }
        }
    }

    private static Duration Milliseconds(double value) =>
        TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? value : 0);

    private static void Set(IAnimatable target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double value, double duration,
        double delay = 0, Action? completed = null)
    {
        var animation = new DoubleAnimation(value, Milliseconds(duration))
        {
            BeginTime = Milliseconds(delay).TimeSpan,
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
        };
        if (completed is not null)
        {
            animation.Completed += (_, _) => completed();
        }
        target.BeginAnimation(property, animation);
    }

    #endregion

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();

    private void FavoriteClicked(object? sender, EventArgs e) => FavoriteToggled?.Invoke(sender, e);

    private void SheetsClicked(object sender, RoutedEventArgs e) => SheetsRequested?.Invoke(sender, e);

    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is not { } window)
        {
            return;
        }

        // This screen covers the title bar, so its top edge moves and maximizes the window instead.
        if (e.ClickCount == 2)
        {
            window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else if (window.WindowState == WindowState.Normal)
        {
            window.DragMove();
        }
    }
}
