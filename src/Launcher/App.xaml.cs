/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Argus.Memory;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.Common;

namespace Launcher;

/// <summary>
/// Hosts the launcher. It runs in the tray until the user exits it, and only one copy runs at a time.
/// </summary>
public partial class App : MosaicApp<AppSettings, LauncherViewModel>
{
    /// <summary>
    /// The command line argument that starts the launcher without opening it.
    /// </summary>
    public const string TrayArgument = "--tray";

    private const string InstanceName = @"Local\MosaicLauncher";

    private Mutex? _instance;
    private EventWaitHandle? _openRequest;
    private RegisteredWaitHandle? _openRequestWait;
    private MainWindow? _window;

    /// <summary>
    /// Gets the folder that holds the launcher's settings file.
    /// </summary>
    public static string SettingsFolder => AppServices.GetRequiredService<LocalSettings>().DocumentsFolder ?? "";

    /// <summary>
    /// Saves the settings, then copies them to a dated file in the same folder.
    /// </summary>
    /// <returns>The path of the backup.</returns>
    public static string BackUpSettings()
    {
        SaveAppSettingsOrThrow();
        return SettingsBackup.Create(SettingsFolder, DateTime.Today);
    }

    private void App_OnStartup(object sender, StartupEventArgs e)
    {
        AppFolder = @"Apps\MosaicLauncher";
        ProgId = "Mosaic_Launcher";

        _openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Open");
        _instance = new Mutex(true, InstanceName, out var isFirst);

        if (!isFirst)
        {
            // Ask the copy that is already running to open, and leave its settings alone.
            NativeMethods.AllowSetForegroundWindow(-1);
            _openRequest.Set();
            SkipSaveOnExit = true;
            this.Shutdown();
            return;
        }

        base.OnStartup(e);
        AppServices.AddSingleton(new ScriptHost());
        _window = new MainWindow();

        // Windows is about to close the launcher, so ask about scripts that are not saved.
        this.SessionEnding += (_, args) => args.Cancel = !Launcher.MainWindow.CloseScriptEditors();
        _openRequestWait = ThreadPool.RegisterWaitForSingleObject(_openRequest,
            (_, _) => this.Dispatcher.BeginInvoke(() => _window.OpenLauncher()), null, Timeout.Infinite, false);

        if (!e.Args.Contains(TrayArgument, StringComparer.OrdinalIgnoreCase))
        {
            _window.OpenLauncher();
        }
    }

    private void App_OnExit(object sender, ExitEventArgs e)
    {
        _openRequestWait?.Unregister(null);
        _window?.Dispose();
        base.OnExit(e);
        _openRequest?.Dispose();
        _instance?.Dispose();
    }
}
