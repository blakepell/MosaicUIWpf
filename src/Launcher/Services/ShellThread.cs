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
/// Runs Windows shell calls away from the user interface. The shell's objects need a single-threaded apartment.
/// </summary>
internal static class ShellThread
{
    private static readonly Lazy<Dispatcher> Shared = new(() =>
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        Start(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        });
        ready.Wait();
        return dispatcher!;
    });

    /// <summary>
    /// Runs quick work, one call at a time.
    /// </summary>
    public static Task<T> RunAsync<T>(Func<T> work) => Shared.Value.InvokeAsync(work, DispatcherPriority.Normal).Task;

    /// <summary>
    /// Runs work on a thread of its own, because it can wait for the user.
    /// </summary>
    public static Task<T> RunAloneAsync<T>(Func<T> work)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Start(() =>
        {
            try
            {
                result.SetResult(work());
            }
            catch (Exception ex)
            {
                result.SetException(ex);
            }
        });
        return result.Task;
    }

    private static void Start(ThreadStart work)
    {
        var thread = new Thread(work) { IsBackground = true, Name = "Launcher shell" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
}
