/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows.Media.Animation;

namespace Launcher.Controls;

/// <summary>
/// The launcher's animation timing.
/// </summary>
internal static class Motion
{
    private static readonly KeySpline Decelerate = CreateSpline(0.1, 0.9, 0.2, 1);
    private static readonly KeySpline Accelerate = CreateSpline(0.7, 0, 1, 0.5);

    /// <summary>
    /// Gets a value that indicates whether Windows is set to show animations.
    /// </summary>
    public static bool IsEnabled => SystemParameters.ClientAreaAnimation;

    /// <summary>
    /// Animates a property from its current value to another one, which it keeps.
    /// </summary>
    public static void Animate(IAnimatable target, DependencyProperty property, double to, int milliseconds, bool isLeaving = false,
        Action? completed = null)
    {
        var owner = (DependencyObject)target;

        if (!IsEnabled || milliseconds == 0)
        {
            target.BeginAnimation(property, null);
            owner.SetValue(property, to);
            completed?.Invoke();
            return;
        }

        // With no starting key frame, the animation starts from wherever an interrupted one left the property.
        var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(milliseconds) };
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), isLeaving ? Accelerate : Decelerate));

        if (completed is not null)
        {
            animation.Completed += (_, _) => completed();
        }

        target.BeginAnimation(property, animation);
    }

    /// <summary>
    /// Stops any animation on a property and sets its value.
    /// </summary>
    public static void Set(IAnimatable target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    private static KeySpline CreateSpline(double x1, double y1, double x2, double y2)
    {
        var spline = new KeySpline(x1, y1, x2, y2);
        spline.Freeze();
        return spline;
    }
}
