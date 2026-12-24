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
using Mosaic.UI.Wpf.Controls.Scripting;

namespace Launcher.Services;

/// <summary>
/// Runs the launcher's scripts. The application has one, so every script shares the same environment, and a value that
/// one script stores in <c>globals</c> is there for the next.
/// </summary>
public sealed class ScriptHost
{
    private readonly Dictionary<LaunchItem, CancellationTokenSource> _running = [];

    /// <summary>
    /// Gets the environment that scripts run in and that the script editor completes names from. It is created when it
    /// is first needed, on the UI thread.
    /// </summary>
    public ScriptEnvironment Environment => field ??= CreateEnvironment();

    /// <summary>
    /// Returns whether an item's script is running.
    /// </summary>
    public bool IsRunning(LaunchItem item) => _running.ContainsKey(item);

    /// <summary>
    /// Runs an item's script on a worker thread and records the launch. Call this on the UI thread.
    /// </summary>
    /// <param name="item">The item whose script runs.</param>
    /// <param name="arguments">What the user typed after the script's name.</param>
    /// <returns>
    /// The outcome once the script ends. Its error is <see langword="null"/> when the script was stopped.
    /// </returns>
    internal async Task<LaunchResult> RunAsync(LaunchItem item, string arguments = "")
    {
        if (this.IsRunning(item))
        {
            throw new InvalidOperationException("The script is already running.");
        }

        using var cancellation = new CancellationTokenSource();
        _running.Add(item, cancellation);
        item.RecordLaunch(DateTimeOffset.Now);

        try
        {
            await this.Environment.ExecuteAsync(ScriptArguments.Apply(item.Script, arguments), cancellation.Token);
            return new LaunchResult(true);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return new LaunchResult(false);
        }
        catch (Exception ex)
        {
            // A script can fail with any exception, and none of them may close the launcher.
            Trace.TraceWarning("The script {0} failed: {1}", item.Name, ex);
            return new LaunchResult(false, (ex.InnerException ?? ex).Message);
        }
        finally
        {
            _running.Remove(item);
        }
    }

    /// <summary>
    /// Asks an item's script to stop. A script that is inside a .NET call stops when that call returns.
    /// </summary>
    public void Stop(LaunchItem item)
    {
        if (_running.TryGetValue(item, out var cancellation))
        {
            cancellation.Cancel();
        }
    }

    private static ScriptEnvironment CreateEnvironment()
    {
        var environment = new ScriptEnvironment();
        RegisterObjects(environment);
        return environment;
    }

    /// <summary>
    /// Registers the launcher's own objects, which scripts can call in addition to the standard modules such as
    /// <c>ui</c> and <c>process</c>. Registering an object also adds it to the script editor's completion list.
    /// </summary>
    private static void RegisterObjects(ScriptEnvironment environment)
    {
        // For example: environment.RegisterObject("launcher", new LauncherScriptCommands());
    }
}
