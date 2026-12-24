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
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using Mosaic.UI.Wpf.Themes;

namespace MusicVault.Chords;

/// <summary>Monospaced chord sheet reader with continuous and paged layouts.</summary>
[TemplatePart(Name = "PART_Scroll", Type = typeof(ScrollViewer))]
public sealed class ChordSheetViewer : Control
{
    private ScrollViewer? _scroll;
    private int _page;
    private int _columns = 1;
    private int _count;
    public event EventHandler? PreferencesChanged;

    public static readonly DependencyProperty DocumentProperty = DependencyProperty.Register(
        nameof(Document), typeof(ChordDocument), typeof(ChordSheetViewer), new PropertyMetadata(null, Refresh));

    public ChordDocument? Document
    {
        get => (ChordDocument?)GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public static readonly DependencyProperty SideBySideProperty = DependencyProperty.Register(
        nameof(SideBySide), typeof(bool), typeof(ChordSheetViewer), new PropertyMetadata(false, Refresh));

    public bool SideBySide
    {
        get => (bool)GetValue(SideBySideProperty);
        set => SetValue(SideBySideProperty, value);
    }

    public static readonly DependencyProperty SemitonesProperty = DependencyProperty.Register(
        nameof(Semitones), typeof(int), typeof(ChordSheetViewer), new PropertyMetadata(0, Refresh));

    public int Semitones
    {
        get => (int)GetValue(SemitonesProperty);
        set => SetValue(SemitonesProperty, value);
    }

    public static readonly DependencyProperty UseFlatsProperty = DependencyProperty.Register(
        nameof(UseFlats), typeof(bool), typeof(ChordSheetViewer), new PropertyMetadata(false, Refresh));

    public bool UseFlats
    {
        get => (bool)GetValue(UseFlatsProperty);
        set => SetValue(UseFlatsProperty, value);
    }

    public static readonly DependencyProperty ShowSectionsProperty = DependencyProperty.Register(
        nameof(ShowSections), typeof(bool), typeof(ChordSheetViewer), new PropertyMetadata(true, Refresh));

    public bool ShowSections
    {
        get => (bool)GetValue(ShowSectionsProperty);
        set => SetValue(ShowSectionsProperty, value);
    }

    public static readonly DependencyProperty ShowCommentsProperty = DependencyProperty.Register(
        nameof(ShowComments), typeof(bool), typeof(ChordSheetViewer), new PropertyMetadata(true, Refresh));

    public bool ShowComments
    {
        get => (bool)GetValue(ShowCommentsProperty);
        set => SetValue(ShowCommentsProperty, value);
    }

    /// <summary>
    /// Identifies the brush that draws chord names.
    /// </summary>
    public static readonly DependencyProperty ChordBrushProperty = DependencyProperty.Register(
        nameof(ChordBrush), typeof(Brush), typeof(ChordSheetViewer));

    /// <inheritdoc cref="ChordBrushProperty"/>
    public Brush? ChordBrush
    {
        get => (Brush?)GetValue(ChordBrushProperty);
        set => SetValue(ChordBrushProperty, value);
    }

    private static readonly DependencyPropertyKey PageLabelKey = DependencyProperty.RegisterReadOnly(
        nameof(PageLabel), typeof(string), typeof(ChordSheetViewer), new PropertyMetadata(""));
    public static readonly DependencyProperty PageLabelProperty = PageLabelKey.DependencyProperty;
    public string PageLabel => (string)GetValue(PageLabelProperty);

    public RelayCommand NextPage { get; }
    public RelayCommand PreviousPage { get; }
    public RelayCommand RaiseKey { get; }
    public RelayCommand LowerKey { get; }
    public RelayCommand ResetKey { get; }

    public ChordSheetViewer()
    {
        NextPage = new(() => Move(1), () => _page + _columns < _count);
        PreviousPage = new(() => Move(-1), () => _page > 0);
        RaiseKey = new(() => Shift(Semitones + 1));
        LowerKey = new(() => Shift(Semitones - 1));
        ResetKey = new(() => Shift(0));
        SizeChanged += (_, _) => DrawPages();
        InputBindings.Add(new KeyBinding(NextPage, Key.PageDown, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(PreviousPage, Key.PageUp, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(RaiseKey, Key.Add, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(LowerKey, Key.Subtract, ModifierKeys.None));
    }

    private void Shift(int value) => SetCurrentValue(SemitonesProperty, value % 12);

    private void Move(int direction)
    {
        _page += direction * _columns;
        DrawPages();
        _scroll?.ScrollToHome();
    }

    private static void Refresh(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var viewer = (ChordSheetViewer)sender;
        if (args.Property == DocumentProperty || args.Property == SideBySideProperty)
        {
            viewer._page = 0;
            viewer._scroll?.ScrollToHome();
        }
        viewer.DrawPages();
        if (args.Property != DocumentProperty && args.Property != SideBySideProperty)
            viewer.PreferencesChanged?.Invoke(viewer, EventArgs.Empty);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == FontSizeProperty || e.Property == FontFamilyProperty) DrawPages();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _scroll = GetTemplateChild("PART_Scroll") as ScrollViewer;
        DrawPages();
    }

    private void DrawPages()
    {
        if (_scroll == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var rows = Document?.Render(Semitones, UseFlats, ShowSections, ShowComments).ToArray() ?? [];
        var lineHeight = Math.Ceiling(FontSize * 1.35);
        var body = new StackPanel { Orientation = Orientation.Horizontal };
        List<SheetRow[]> pages = SideBySide
            ? SheetPages.Split(rows, (int)((ActualHeight - 22) / lineHeight))
            : [rows];
        _count = pages.Count;
        var width = ActualWidth - 22;
        _columns = 1;
        if (SideBySide && _count > 1)
        {
            var probe = new TextBlock { FontFamily = FontFamily, FontSize = FontSize };
            double widest = 0;
            foreach (var row in rows)
            {
                probe.Text = row.Text;
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                widest = Math.Max(widest, probe.DesiredSize.Width);
            }
            _columns = Math.Clamp((int)(width / (widest + 32)), 1, _count);
        }
        _page = Math.Max(0, Math.Min(_page, _count - 1)) / _columns * _columns;
        for (int i = _page; i < Math.Min(_page + _columns, _count); i++)
        {
            var block = new TextBlock
            {
                LineHeight = lineHeight, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(14, 6, 14, 6), MinWidth = Math.Max(0, width / _columns - 30)
            };
            foreach (var row in pages[i])
            {
                if (block.Inlines.Count > 0) block.Inlines.Add(new LineBreak());
                var run = new Run(row.Text);
                if (row.Kind == RowKind.Section) run.FontWeight = FontWeights.Bold;
                if (row.Kind == RowKind.Chords)
                {
                    run.SetBinding(ForegroundProperty, new Binding(nameof(ChordBrush)) { Source = this });
                }
                else
                {
                    run.SetResourceReference(ForegroundProperty, row.Kind == RowKind.Comment
                        ? MosaicTheme.ControlTextSecondaryForegroundBrush : MosaicTheme.ControlTextForegroundBrush);
                }
                block.Inlines.Add(run);
            }
            var border = new Border { Child = block, BorderThickness = new Thickness(i == _page ? 0 : 1, 0, 0, 0) };
            border.SetResourceReference(Border.BorderBrushProperty, MosaicTheme.ControlBorderBrush);
            body.Children.Add(border);
        }
        _scroll.Content = body;
        var last = Math.Min(_page + _columns, _count);
        var range = _columns == 1 ? $"{last}" : $"{_page + 1}–{last}";
        SetValue(PageLabelKey, SideBySide ? $"{range} of {_count}" : "");
        NextPage.NotifyCanExecuteChanged();
        PreviousPage.NotifyCanExecuteChanged();
    }
}
