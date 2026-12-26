/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Windows.Automation;

namespace Launcher.Controls;

/// <summary>
/// Shows a hot key and, after a click, reads a new one from the keyboard.
/// </summary>
public sealed class HotKeyBox : Button
{
    private HotKeyRecorder? _recorder;

    /// <summary>
    /// Identifies the <see cref="HotKey"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty HotKeyProperty = DependencyProperty.Register(nameof(HotKey), typeof(HotKey), typeof(HotKeyBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((HotKeyBox)d).OnHotKeyChanged()));

    /// <summary>
    /// Identifies the <see cref="IdleHint"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty IdleHintProperty = DependencyProperty.Register(nameof(IdleHint), typeof(string), typeof(HotKeyBox),
        new FrameworkPropertyMetadata("", (d, _) => ((HotKeyBox)d).StopRecording()));

    /// <summary>
    /// Identifies the <see cref="Hint"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(HotKeyBox),
        new FrameworkPropertyMetadata(""));

    /// <summary>
    /// Initializes a new instance of the <see cref="HotKeyBox"/> class.
    /// </summary>
    public HotKeyBox()
    {
        this.StopRecording();
        this.Unloaded += (_, _) => this.StopRecording();
    }

    /// <summary>
    /// Occurs when <see cref="HotKey"/> changes.
    /// </summary>
    public event EventHandler? HotKeyChanged;

    /// <summary>
    /// Gets or sets the hot key, or <see langword="null"/> when there is none.
    /// </summary>
    public HotKey? HotKey
    {
        get => (HotKey?)this.GetValue(HotKeyProperty);
        set => this.SetValue(HotKeyProperty, value);
    }

    /// <summary>
    /// Gets or sets the hint to show while no keys are being read.
    /// </summary>
    public string IdleHint
    {
        get => (string)this.GetValue(IdleHintProperty);
        set => this.SetValue(IdleHintProperty, value);
    }

    /// <summary>
    /// Gets what the user can do now, or why the last keys were not accepted.
    /// </summary>
    public string Hint
    {
        get => (string)this.GetValue(HintProperty);
        private set => this.SetValue(HintProperty, value);
    }

    /// <summary>
    /// Gets or sets a function that returns why a hot key is not available, or <see langword="null"/> when it is.
    /// </summary>
    public Func<HotKey, string?>? FindConflict { get; set; }

    /// <summary>
    /// Changes the hot key unless it is not available, in which case <see cref="Hint"/> says why.
    /// </summary>
    public void TrySetHotKey(HotKey hotKey)
    {
        var problem = this.FindConflict?.Invoke(hotKey);
        if (problem is null)
        {
            this.SetCurrentValue(HotKeyProperty, hotKey);
        }

        this.StopRecording(problem);
    }

    protected override void OnClick()
    {
        base.OnClick();

        if (_recorder is not null)
        {
            this.StopRecording();
            return;
        }

        // Losing the keyboard focus ends the recording, and a click through UI Automation does not set it.
        this.Focus();
        _recorder = new HotKeyRecorder(keys => this.ShowText($"{keys} ..."), this.FinishRecording);

        if (!_recorder.IsActive)
        {
            this.StopRecording("Windows did not allow the launcher to read the keys");
            return;
        }

        this.ShowText("Press the keys...");
        this.Hint = "Release them to save. Esc cancels.";
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);

        if (_recorder is not null)
        {
            this.StopRecording();
        }
    }

    private void OnHotKeyChanged()
    {
        this.StopRecording();
        this.HotKeyChanged?.Invoke(this, EventArgs.Empty);
    }

    private void FinishRecording(HotKey? hotKey, string? problem)
    {
        if (hotKey is null)
        {
            this.StopRecording(problem);
        }
        else
        {
            this.TrySetHotKey(hotKey);
        }
    }

    private void StopRecording(string? problem = null)
    {
        _recorder?.Dispose();
        _recorder = null;
        this.ShowText(this.HotKey?.ToString() ?? "None");
        this.Hint = problem ?? this.IdleHint;
    }

    private void ShowText(string text)
    {
        this.Content = text;
        AutomationProperties.SetItemStatus(this, text);
    }
}
