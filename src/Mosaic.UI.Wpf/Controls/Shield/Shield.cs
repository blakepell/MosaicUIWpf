/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

// ReSharper disable CheckNamespace

using System.Windows.Markup;

namespace Mosaic.UI.Wpf.Controls
{
    /// <summary>
    /// A shield component (shows a property and a value).
    /// </summary>
    [ContentProperty(nameof(Value))]
    public class Shield : Control
    {
        /// <summary>
        /// Identifies the <see cref="Label"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
            nameof(Label), typeof(string), typeof(Shield), new PropertyMetadata(default(string)));

        /// <summary>
        /// Gets or sets the label text associated with this element.
        /// </summary>
        public string Label
        {
            get => (string)GetValue(LabelProperty);
            set => SetValue(LabelProperty, value);
        }

        /// <summary>
        /// Identifies the <see cref="Value"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(object), typeof(Shield), new PropertyMetadata(default(object)));

        /// <summary>
        /// Gets or sets the value associated with this property.   
        /// </summary>
        public object Value
        {
            get => GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        /// <summary>
        /// The default brush used to render the label area background.
        /// </summary>
        private static readonly Brush DefaultLabelBackgroundBrush = CreateFrozenBrush(Color.FromRgb(0x55, 0x55, 0x55));

        /// <summary>
        /// Identifies the <see cref="LabelBackgroundBrush"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty LabelBackgroundBrushProperty = DependencyProperty.Register(
            nameof(LabelBackgroundBrush), typeof(Brush), typeof(Shield), new FrameworkPropertyMetadata(DefaultLabelBackgroundBrush));

        /// <summary>
        /// Gets or sets the background brush used to render the label area.
        /// </summary>
        public Brush LabelBackgroundBrush
        {
            get => (Brush)GetValue(LabelBackgroundBrushProperty);
            set => SetValue(LabelBackgroundBrushProperty, value);
        }

        /// <summary>
        /// Identifies the <see cref="LabelForegroundBrush"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty LabelForegroundBrushProperty = DependencyProperty.Register(
            nameof(LabelForegroundBrush), typeof(Brush), typeof(Shield), new FrameworkPropertyMetadata(Brushes.White));

        /// <summary>
        /// Gets or sets the brush used to paint the foreground of the label text.
        /// </summary>
        public Brush LabelForegroundBrush
        {
            get => (Brush)GetValue(LabelForegroundBrushProperty);
            set => SetValue(LabelForegroundBrushProperty, value);
        }

        /// <summary>
        /// Identifies the <see cref="ValueBackgroundBrush"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty ValueBackgroundBrushProperty = DependencyProperty.Register(
            nameof(ValueBackgroundBrush), typeof(Brush), typeof(Shield), new FrameworkPropertyMetadata(Brushes.DodgerBlue));

        /// <summary>
        /// Gets or sets the background brush used to render the value area.
        /// </summary>
        public Brush ValueBackgroundBrush
        {
            get => (Brush)GetValue(ValueBackgroundBrushProperty);
            set => SetValue(ValueBackgroundBrushProperty, value);
        }

        /// <summary>
        /// Identifies the <see cref="ValueForegroundBrush"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty ValueForegroundBrushProperty = DependencyProperty.Register(
            nameof(ValueForegroundBrush), typeof(Brush), typeof(Shield), new FrameworkPropertyMetadata(Brushes.White));

        /// <summary>
        /// Gets or sets the brush used to paint the foreground of the value display.
        /// </summary>
        public Brush ValueForegroundBrush
        {
            get => (Brush)GetValue(ValueForegroundBrushProperty);
            set => SetValue(ValueForegroundBrushProperty, value);
        }

        /// <summary>
        /// Identifies the <see cref="CornerRadius"/> dependency property.
        /// </summary>
        public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
            nameof(CornerRadius), typeof(CornerRadius), typeof(Shield), new PropertyMetadata(new CornerRadius(0)));

        /// <summary>
        /// Gets or sets the radius of the corners for the shield.
        /// </summary>
        public CornerRadius CornerRadius
        {
            get => (CornerRadius)GetValue(CornerRadiusProperty);
            set => SetValue(CornerRadiusProperty, value);
        }

        /// <summary>
        /// Initializes static metadata for the <see cref="Shield"/> class.
        /// </summary>
        static Shield()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(Shield), new FrameworkPropertyMetadata(typeof(Shield)));
        }

        /// <summary>
        /// Creates a frozen <see cref="SolidColorBrush"/> so it can be safely shared as a default value.
        /// </summary>
        /// <param name="color">The color of the brush.</param>
        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
