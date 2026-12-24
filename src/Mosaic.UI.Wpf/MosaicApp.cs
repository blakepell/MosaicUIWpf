/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Argus.Collections;
using Argus.IO;
using Mosaic.UI.Wpf.Common;
using Mosaic.UI.Wpf.Interfaces;
using Mosaic.UI.Wpf.Themes;
using System.Collections.Concurrent;
using System.Runtime;
using System.Text.Json;
using Mosaic.UI.Wpf.Logging;

namespace Mosaic.UI.Wpf
{
    /// <summary>
    /// Mosaic UI Application class to manage themes and resources.
    /// </summary>
    public abstract class MosaicApp<TSettings, TApplicationViewModel> : Application
        where TSettings : class, new()
        where TApplicationViewModel : class, new()
    {
        /// <summary>
        /// The name of the application folder to use wherever it's base folder is stored.
        /// </summary>
        public static string AppFolder { get; set; } = @"Apps\MosaicTemplateApp";

        /// <summary>
        /// Program ID used for file association with Windows.
        /// </summary>
        public static string ProgId { get; set; } = "Mosaic_MosaicTemplateApp";

        /// <summary>
        /// The command line arguments passed into the application on startup.
        /// </summary>
        public static string[]? CommandLineArguments { get; set; }

        /// <summary>
        /// Whether command line arguments were passed in or not.
        /// </summary>
        public static bool HasArguments { get; set; }

        /// <summary>
        /// If the App has completed initialization as per the ApexGateApp class.
        /// </summary>
        public static bool Initialized { get; set; } = false;

        /// <summary>
        /// If the App should use multicore JIT to speed startup times.  This if enabled will create some preprocessed
        /// code that the JIT will then not have to do at runtime.  It stores this in the location provided in OnStartup.
        /// </summary>
        public static bool UseMultiCoreJit { get; set; } = false;

        /// <summary>
        /// Cancellation tokens for this app that are in play or were in play.
        /// </summary>
        public static ThreadSafeList<CancellationTokenSource> CancellationTokenSource { get; set; } = new();

        /// <summary>
        /// Gets or sets a thread-safe collection of cached resource dictionaries, keyed by their identifiers.
        /// </summary>
        private static ConcurrentDictionary<string, ResourceDictionary> CachedResources { get; set; }

        /// <summary>
        /// If the app should not save the settings on exit.  This will be used when it exits early before
        /// settings are even loaded (as to not save out and corrupt an existing settings file).
        /// </summary>
        public static bool SkipSaveOnExit { get; set; } = false;

        /// <summary>
        /// If the user's settings were loaded (or there weren't any).  AppSettings.json isn't saved unless this is
        /// true so defaults can't replace settings that couldn't be loaded.
        /// </summary>
        private static bool _appSettingsLoaded;

        /// <summary>
        /// Initializes static members of the <see cref="MosaicApp"/> class.
        /// </summary>
        static MosaicApp()
        {
            CachedResources = new();
        }

        protected new void OnStartup(StartupEventArgs e)
        {
            if (UseMultiCoreJit)
            {
                try
                {
                    // JIT performance optimization, disabled by default but can be changed by the calling program.
                    ProfileOptimization.SetProfileRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                    ProfileOptimization.StartProfile($"{ProgId}.Startup.Profile");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Error: MultiCoreJit", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            // Populate the command line arguments if we have any.
            if (e.Args.Length > 0)
            {
                HasArguments = true;
                CommandLineArguments = e.Args;
            }

            // Load our persisted settings.
            LoadSettings();

            // Create a new instance of the application view model and register it with DI.
            var appVm = new TApplicationViewModel();
            AppServices.AddSingleton(appVm);

            Initialized = true;

        }

        /// <summary>
        /// OnExit that the calling application should call into for any shared code to run on
        /// application exit.
        /// </summary>
        /// <param name="e"></param>
        protected new void OnExit(ExitEventArgs e)
        {
            if (SkipSaveOnExit)
            {
                return;
            }

            SaveSettings();
        }

        /// <summary>
        /// Loads the AppSettings.
        /// </summary>
        public static void LoadSettings()
        {
            try
            {
                // First, get the client settings file that will tell us where we load our AppSettings from.
                var appFolderFs = new JsonFileService(Environment.SpecialFolder.LocalApplicationData, AppFolder);
                var clientSettings = SettingsFile.Load<LocalSettings>(appFolderFs, "LocalSettings.json") ?? new();

                // If there is no document folder set, use the default document folder in the users documents.
                if (string.IsNullOrWhiteSpace(clientSettings.DocumentsFolder))
                {
                    clientSettings.DocumentsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppFolder);
                }

                SettingsFile.Save(appFolderFs, clientSettings, "LocalSettings.json");

                // Put the client settings in DI.
                AppServices.AddSingleton(clientSettings);

                // Set up our JSON file service for the folder the user designates to save app content in.
                var fs = new JsonFileService(clientSettings.DocumentsFolder);

                // Add the documents JsonFileService into DI since it will be our most used.
                AppServices.AddSingleton(fs);

                // Try to read the settings in from the location.
                var appSettings = SettingsFile.Load<TSettings>(fs, "AppSettings.json");
                bool isNew = appSettings == null;
                appSettings ??= new();

                // Add the settings into the DI container.
                AppServices.AddSingleton(appSettings);
                _appSettingsLoaded = true;

                // Didn't exist, save it.
                if (isNew)
                {
                    SettingsFile.Save(fs, appSettings, "AppSettings.json");
                }

                if (appSettings is IAppSettings settings)
                {
                    AppServices.AddSingleton(settings);

                    settings.ApplicationDataFolder = appFolderFs.FolderPath;

                    // This won't save with the AppSettings, but it is being placed on the AppSettings
                    // so the user can edit it with the settings in a PropertyGrid.
                    settings.ClientSettings = clientSettings;

                    var theme = AppServices.GetRequiredService<ThemeManager>();
                    theme.Theme = settings.Theme;
                }
            }
            catch (SettingsNotLoadedException ex)
            {
                // The user chose to close, or a file couldn't be set aside.  Exit now, this skips OnExit so
                // nothing is saved.
                if (ex.InnerException != null)
                {
                    System.Windows.MessageBox.Show(ex.Message, "Load Settings Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }

                Environment.Exit(1);
            }
            catch (Exception ex)
            {
                string message = _appSettingsLoaded ? ex.Message : $"{ex.Message}\n\nDefault settings will be used and changes to them will not be saved.";
                System.Windows.MessageBox.Show(message, "Load Settings Error", MessageBoxButton.OK, MessageBoxImage.Error);

                if (!AppServices.IsSingletonRegistered<TSettings>())
                {
                    AppServices.AddSingleton(new TSettings());
                }
            }
        }

        /// <summary>
        /// Saves the AppSettings.
        /// </summary>
        public static void SaveSettings()
        {
            // Save the client settings
            SaveClientSettings();

            // Save the app settings.
            SaveAppSettings();
        }

        /// <summary>
        /// Saves AppSettings.json in the ClientSettings documents folder.
        /// </summary>
        public static void SaveAppSettings()
        {
            if (!_appSettingsLoaded)
            {
                Logger.LogError("SaveAppSettings(): The settings were never loaded. Save aborted.");
                return;
            }

            try
            {
                SaveAppSettingsOrThrow();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Save Settings Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Saves AppSettings.json in the ClientSettings documents folder, for callers that need to know if the save
        /// failed.  <see cref="SaveAppSettings"/> shows the error to the user instead.
        /// </summary>
        /// <exception cref="InvalidOperationException">The user's settings were never loaded.</exception>
        protected static void SaveAppSettingsOrThrow()
        {
            if (!_appSettingsLoaded)
            {
                throw new InvalidOperationException("Your settings could not be loaded when the application started, so they will not be replaced.");
            }

            var appSettings = AppServices.GetRequiredService<TSettings>();
            var fs = AppServices.GetRequiredService<JsonFileService>();

            fs.JsonSerializerOptions = new JsonSerializerOptions()
            {
                WriteIndented = true
            };

            SettingsFile.Save(fs, appSettings, "AppSettings.json");
        }

        /// <summary>
        /// Saves the LocalSettings.json file.  This file is specific to this computer and it holds the pointer
        /// to where the AppSettings file is saved.
        /// </summary>
        public static void SaveClientSettings()
        {
            try
            {
                if (!AppServices.IsRegistered<LocalSettings>())
                {
                    MessageBox.Show("SaveClientSettings(): LocalSettings was not registered. Save aborted.", "Save Settings Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var clientSettings = AppServices.GetRequiredService<LocalSettings>();
                var appFolderFs = new JsonFileService(Environment.SpecialFolder.LocalApplicationData, AppFolder);
                SettingsFile.Save(appFolderFs, clientSettings, "LocalSettings.json");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Save Settings Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
