/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.ComponentModel;
using System.Windows.Threading;
using Mosaic.UI.Wpf.Controls.Scripting;

namespace MusicVault;

/// <summary>Provides scripts with library and queue records and controls Music Vault playback.</summary>
[ScriptModule(Name = "client", Description = "Browse Music Vault's loaded playlists and queue or control playback.")]
public sealed class VaultScriptClient
{
    private readonly VaultViewModel _vault;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _playbackCommands = new(1);

    internal VaultScriptClient(VaultViewModel vault, Dispatcher dispatcher)
    {
        _vault = vault;
        _dispatcher = dispatcher;
    }

    /// <summary>Gets a snapshot of the playlist records loaded in the sidebar.</summary>
    [Description("A snapshot of the playlist records loaded in the sidebar.")]
    public IReadOnlyList<Playlist> Playlists =>
        _dispatcher.Invoke(() => _vault.Playlists.Select(playlist => playlist with { }).ToArray());

    /// <summary>Gets a snapshot of track records in queue order, including duplicates.</summary>
    [Description("A snapshot of track records in queue order, including duplicates.")]
    public IReadOnlyList<Track> NowPlaying =>
        _dispatcher.Invoke(() => _vault.Queue.Select(item => item.Track with { }).ToArray());

    /// <summary>Starts or resumes the current track, or starts the first queued track if none is selected.</summary>
    [Description("Starts or resumes playback. Await it to wait for completion.")]
    public Task Play() => DispatchAsync(() => _vault.SetPlayingAsync(true));

    /// <summary>Stops playback and resets the current track to the beginning.</summary>
    [Description("Stops playback and resets the current track to the beginning.")]
    public Task Stop() => DispatchAsync(_vault.StopPlaybackAsync);

    /// <summary>Advances using the player's current shuffle and repeat settings.</summary>
    [Description("Advances using the current shuffle and repeat settings.")]
    public Task MoveNext() => DispatchAsync(_vault.MoveNextAsync);

    /// <summary>Plays the previous track using the current shuffle history and repeat settings.</summary>
    [Description("Plays the previous track using the current shuffle history and repeat settings.")]
    public Task MovePrevious() => DispatchAsync(() => _vault.MovePreviousAsync());

    /// <summary>Plays the first track in the displayed queue.</summary>
    [Description("Plays the first track in the displayed queue.")]
    public Task MoveFirst() => DispatchAsync(_vault.MoveFirstAsync);

    /// <summary>Plays the final track in the displayed queue.</summary>
    [Description("Plays the final track in the displayed queue.")]
    public Task MoveLast() => DispatchAsync(_vault.MoveLastAsync);

    /// <summary>Pauses the current track at its current position.</summary>
    [Description("Pauses playback at the current position.")]
    public Task Pause() => DispatchAsync(() => _vault.SetPlayingAsync(false));

    /// <summary>Enables shuffle.</summary>
    [Description("Enables shuffle.")]
    public Task ShuffleOn() => DispatchAsync(() => { _vault.Shuffle = true; });

    /// <summary>Disables shuffle.</summary>
    [Description("Disables shuffle.")]
    public Task ShuffleOff() => DispatchAsync(() => { _vault.Shuffle = false; });

    /// <summary>Repeats the current track when it ends.</summary>
    [Description("Repeats the current track when it ends.")]
    public Task RepeatOne() => DispatchAsync(() => { _vault.Repeat = RepeatMode.One; });

    /// <summary>Repeats the queue when it ends.</summary>
    [Description("Repeats the queue when it ends.")]
    public Task RepeatAll() => DispatchAsync(() => { _vault.Repeat = RepeatMode.All; });

    private Task DispatchAsync(Action action) => DispatchAsync(() =>
    {
        action();
        return Task.CompletedTask;
    });

    private Task DispatchAsync(Func<Task> action) =>
        _dispatcher.InvokeAsync(() => RunPlaybackAsync(action)).Task.Unwrap();

    private async Task RunPlaybackAsync(Func<Task> action)
    {
        // Scripts may issue several commands without awaiting each one.
        await _playbackCommands.WaitAsync();
        try
        {
            if (_vault.IsReady)
            {
                await _vault.RunUiAsync(action);
            }
        }
        finally
        {
            _playbackCommands.Release();
        }
    }
}
