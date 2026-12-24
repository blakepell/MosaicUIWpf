/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace Launcher.Services;

/// <summary>
/// Collects the keys that are pressed together until all of them are released.
/// </summary>
internal sealed class HotKeyCapture
{
    private readonly HashSet<int> _held = [];

    /// <summary>
    /// Gets the keys pressed so far.
    /// </summary>
    public HotKey Keys { get; private set; } = new(ModifierKeys.None);

    /// <summary>
    /// Gets a value that indicates whether every key was released.
    /// </summary>
    public bool IsFinished { get; private set; }

    /// <summary>
    /// Gets a value that indicates whether the user pressed Esc on its own.
    /// </summary>
    public bool IsCanceled { get; private set; }

    /// <summary>
    /// Gets a value that indicates whether more than one key that is not a modifier was pressed.
    /// </summary>
    public bool HasExtraKey { get; private set; }

    /// <summary>
    /// Processes one key event.
    /// </summary>
    /// <param name="key">The virtual key code.</param>
    /// <param name="isDown">Whether the key went down.</param>
    /// <param name="wasDown">Whether Windows considers the key down already.</param>
    /// <returns>Whether to hide the event from other programs.</returns>
    public bool Process(int key, bool isDown, bool wasDown)
    {
        if (!isDown)
        {
            // Windows saw the key go down if it was held before the capture began, so it must also see the release.
            if (!_held.Remove(key))
            {
                return false;
            }

            this.IsFinished |= _held.Count == 0;
            return true;
        }

        // Hidden keys never count as down, so a key that is down was held before the capture began and is repeating.
        if (wasDown || !_held.Add(key))
        {
            return true;
        }

        var modifier = HotKeyChord.GetModifier(key);
        var other = modifier == ModifierKeys.None ? KeyInterop.KeyFromVirtualKey(key) : Key.None;

        if (modifier != ModifierKeys.None)
        {
            this.Keys = this.Keys with { Modifiers = this.Keys.Modifiers | modifier };
        }
        else if (other == Key.None)
        {
            // A key that has no name, such as one on a gaming keyboard, cannot be saved.
            _held.Remove(key);
            return false;
        }
        else if (this.Keys.Key == Key.None)
        {
            this.Keys = this.Keys with { Key = other };
            this.IsCanceled = this.Keys == new HotKey(ModifierKeys.None, Key.Escape);
        }
        else if (this.Keys.Key != other)
        {
            this.HasExtraKey = true;
        }

        return true;
    }
}

/// <summary>
/// Reads the next hot key the user presses. Until it is disposed, Windows and other programs, including the launcher's
/// own hot key, do not see the keys.
/// </summary>
internal sealed class HotKeyRecorder : IDisposable
{
    private readonly HotKeyCapture _capture = new();
    private readonly Dispatcher _target = Dispatcher.CurrentDispatcher;
    private readonly Action<HotKey> _changed;
    private readonly Action<HotKey?, string?> _finished;
    private readonly KeyboardHook _hook;
    private bool _isDisposed;

    /// <param name="changed">Called with the keys pressed so far.</param>
    /// <param name="finished">
    /// Called when the keys are released, with the hot key or with why the keys cannot be one. Both are
    /// <see langword="null"/> when the user pressed Esc.
    /// </param>
    /// <remarks>Both are called on the current thread's dispatcher, and not after the recorder is disposed.</remarks>
    public HotKeyRecorder(Action<HotKey> changed, Action<HotKey?, string?> finished)
    {
        _changed = changed;
        _finished = finished;
        _hook = new KeyboardHook(this.OnKey);
    }

    /// <summary>
    /// Gets a value that indicates whether Windows lets the launcher watch the keyboard.
    /// </summary>
    public bool IsActive => _hook.IsActive;

    public void Dispose()
    {
        _isDisposed = true;
        _hook.Dispose();
    }

    private bool OnKey(int key, bool isDown)
    {
        if (_capture.IsFinished)
        {
            return false;
        }

        var keys = _capture.Keys;
        var isHidden = _capture.Process(key, isDown, KeyboardHook.IsDown(key));

        if (_capture.IsFinished)
        {
            var problem = _capture.IsCanceled ? null
                : _capture.HasExtraKey ? "Use only one key besides Ctrl, Alt, Shift, and Windows"
                : _capture.Keys.GetProblem();
            var result = _capture.IsCanceled || problem is not null ? null : _capture.Keys;
            this.Report(() => _finished(result, problem));
        }
        else if (_capture.Keys != keys)
        {
            var current = _capture.Keys;
            this.Report(() => _changed(current));
        }

        return isHidden;
    }

    private void Report(Action action) => _target.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (!_isDisposed)
        {
            action();
        }
    });
}
