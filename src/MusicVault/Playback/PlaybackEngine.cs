/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using NAudio.Wave;

namespace MusicVault;

internal sealed class PlaybackEngine : IDisposable
{
    private Session? _session;
    private Task _stopping = Task.CompletedTask;
    private long _request;
    private bool _disposed;
    private float _volume = 0.7f;

    internal event EventHandler<StoppedEventArgs>? Finished;
    internal bool IsPlaying => _session?.Output.PlaybackState == PlaybackState.Playing;

    internal bool HasSource => _session is not null;

    internal double Duration => _session?.Reader.TotalTime.TotalSeconds ?? 0;

    internal double Position => _session is { } session
        ? Math.Min(Duration, session.Start + session.Output.GetPosition() / (double)session.Reader.WaveFormat.AverageBytesPerSecond)
        : 0;

    internal void SetVolume(double volume)
    {
        _volume = (float)Math.Clamp(volume, 0, 1);
        if (_session is { } session)
        {
            session.Reader.Volume = _volume;
        }
    }

    internal async Task<bool> LoadAsync(string path, double start, bool play)
    {
        var request = ++_request;
        await DetachAsync();
        if (_disposed || request != _request)
        {
            return false;
        }

        var session = await Task.Run(() => Session.Open(path, start));
        if (_disposed || request != _request)
        {
            await session.RetireAsync();
            return false;
        }

        _session = session;
        session.Reader.Volume = _volume;
        // Resuming through the caller's synchronization context keeps player state on the UI thread.
        _ = WatchAsync(session);
        try
        {
            if (play)
            {
                session.Play();
            }
            return true;
        }
        catch
        {
            await DetachAsync();
            throw;
        }
    }

    private async Task WatchAsync(Session session)
    {
        var args = await session.Stopped.Task;
        if (_session == session)
        {
            Finished?.Invoke(this, args);
        }
    }

    internal void TogglePause()
    {
        if (_session is not { } session)
        {
            return;
        }
        if (IsPlaying)
        {
            session.Output.Pause();
        }
        else
        {
            session.Play();
        }
    }

    internal Task EndAsync()
    {
        _request++;
        return DetachAsync();
    }

    private Task DetachAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            _stopping = session.RetireAsync();
        }
        return _stopping;
    }

    public void Dispose()
    {
        _disposed = true;
        _ = EndAsync();
    }

    private sealed class Session(AudioFileReader reader, WaveOutEvent output, double start)
    {
        internal AudioFileReader Reader { get; } = reader;

        internal WaveOutEvent Output { get; } = output;

        internal double Start { get; } = start;

        internal TaskCompletionSource<StoppedEventArgs> Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _started;

        internal static Session Open(string path, double start)
        {
            var reader = new AudioFileReader(path);
            var output = new WaveOutEvent { DesiredLatency = 120 };
            try
            {
                start = Math.Clamp(start, 0, Math.Max(0, reader.TotalTime.TotalSeconds - 0.01));
                reader.CurrentTime = TimeSpan.FromSeconds(start);
                var session = new Session(reader, output, start);
                output.PlaybackStopped += (_, args) => session.Stopped.TrySetResult(args);
                output.Init(reader);
                return session;
            }
            catch
            {
                output.Dispose();
                reader.Dispose();
                throw;
            }
        }

        internal void Play()
        {
            Output.Play();
            _started = true;
        }

        internal Task RetireAsync() => Task.Run(async () =>
        {
            try
            {
                if (_started)
                {
                    Output.Stop();
                    await Stopped.Task.ConfigureAwait(false);
                }
            }
            finally
            {
                Stopped.TrySetResult(new StoppedEventArgs());
                Output.Dispose();
                Reader.Dispose();
            }
        });
    }
}
