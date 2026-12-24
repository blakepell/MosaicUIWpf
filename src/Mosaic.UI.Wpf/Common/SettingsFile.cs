/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Argus.IO;
using Mosaic.UI.Wpf.Logging;
using System.Text.Json;

namespace Mosaic.UI.Wpf.Common
{
    /// <summary>
    /// What to do about a settings file that exists but could not be read.
    /// </summary>
    internal enum SettingsRecoveryChoice
    {
        /// <summary>
        /// Leave every file as it is and don't load any settings.
        /// </summary>
        Close,

        /// <summary>
        /// Try to read the file again.
        /// </summary>
        Retry,

        /// <summary>
        /// Keep the unreadable file under another name and use the backup in its place.
        /// </summary>
        UseBackup,

        /// <summary>
        /// Keep the unreadable file (and its backup) under another name and start with default settings.
        /// </summary>
        StartFresh
    }

    /// <summary>
    /// Describes a settings file that could not be read.
    /// </summary>
    /// <param name="Path">The full path of the settings file.</param>
    /// <param name="Error">Why it couldn't be read, or null if the file is missing but has a backup.</param>
    /// <param name="IsInaccessible">If the file couldn't be opened (e.g. it's locked), so its contents may be fine.</param>
    /// <param name="BackupDate">When the backup was saved, or null if there isn't a backup that can be read.</param>
    internal record SettingsReadFailure(string Path, Exception? Error, bool IsInaccessible, DateTime? BackupDate);

    /// <summary>
    /// Thrown when settings exist but were not loaded.  The caller must not save settings in their place.
    /// </summary>
    /// <remarks>
    /// There is only an inner exception if something went wrong after the user made a choice.
    /// </remarks>
    internal class SettingsNotLoadedException(string message, Exception? innerException = null) : Exception(message, innerException);

    /// <summary>
    /// Reads and writes settings files without ever discarding settings that could not be read.
    /// </summary>
    /// <remarks>
    /// A file that exists is only replaced if this process read it or wrote it.  Any other file is first
    /// kept under another name, and if that isn't possible the save fails instead.
    /// </remarks>
    internal static class SettingsFile
    {
        /// <summary>
        /// The extension added to a settings file's name for the copy of the previous save.
        /// </summary>
        public const string BackupExtension = ".bak";

        private static readonly object _lock = new();

        /// <summary>
        /// The files this process has read or written, and so can replace.
        /// </summary>
        private static readonly HashSet<string> _knownFiles = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Asks the user what to do about a settings file that could not be read.
        /// </summary>
        public static Func<SettingsReadFailure, SettingsRecoveryChoice> Prompt { get; set; } = ShowPrompt;

        /// <summary>
        /// Reads a settings file.  If it exists but can't be read the user decides what happens to it.
        /// </summary>
        /// <typeparam name="T">The type of the settings.</typeparam>
        /// <param name="fs">The file service for the folder the file is in.</param>
        /// <param name="fileName">The name of the settings file.</param>
        /// <returns>The settings, or null if there are none and defaults should be used.</returns>
        /// <exception cref="SettingsNotLoadedException">Settings exist but were not loaded.</exception>
        public static T? Load<T>(JsonFileService fs, string fileName) where T : class
        {
            string path = GetPath(fs, fileName);
            string backupPath = path + BackupExtension;

            while (true)
            {
                var error = TryRead(fs, path, 4, out T? settings);

                if (settings != null)
                {
                    lock (_lock)
                    {
                        _knownFiles.Add(path);
                    }

                    return settings;
                }

                TryRead(fs, backupPath, 0, out T? backup);

                if (error == null && backup == null)
                {
                    return null;
                }

                if (error != null)
                {
                    Log(LogSeverity.Error, $"The settings file {path} could not be read: {error.Message}");
                }

                bool inaccessible = error is IOException or UnauthorizedAccessException;
                DateTime? backupDate = backup != null ? File.GetLastWriteTime(backupPath) : null;
                var choice = Prompt(new SettingsReadFailure(path, error, inaccessible, backupDate));

                try
                {
                    switch (choice)
                    {
                        case SettingsRecoveryChoice.Retry:
                            continue;
                        case SettingsRecoveryChoice.UseBackup when backup != null:
                            lock (_lock)
                            {
                                SetAside(path);
                                ReplaceWithCopy(backupPath, path);
                                _knownFiles.Add(path);
                            }

                            return backup;
                        case SettingsRecoveryChoice.StartFresh:
                            lock (_lock)
                            {
                                SetAside(path);
                                SetAside(backupPath);
                            }

                            return null;
                    }
                }
                catch (Exception ex) when (ex is (IOException or UnauthorizedAccessException))
                {
                    throw new SettingsNotLoadedException($"The settings file {path} could not be set aside, so nothing was loaded: {ex.Message}", ex);
                }

                throw new SettingsNotLoadedException($"The settings file {path} could not be read and was left as it is.");
            }
        }

        /// <summary>
        /// Saves a settings file.  The file is replaced in one step after the new contents are completely on
        /// disk, so an interrupted save leaves the previous settings in place.  The previous save is kept as
        /// a backup.
        /// </summary>
        /// <typeparam name="T">The type of the settings.</typeparam>
        /// <param name="fs">The file service for the folder the file is in.</param>
        /// <param name="settings">The settings to save.</param>
        /// <param name="fileName">The name of the settings file.</param>
        public static void Save<T>(JsonFileService fs, T settings, string fileName) where T : class
        {
            // Serialize everything before touching any files in case it fails.
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(settings, fs.JsonSerializerOptions);
            string path = GetPath(fs, fileName);

            lock (_lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temp = GetTempPath(path);

                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(json);
                        stream.Flush(true);
                    }

                    if (File.Exists(path))
                    {
                        if (_knownFiles.Contains(path))
                        {
                            try
                            {
                                ReplaceWithCopy(path, path + BackupExtension);
                            }
                            catch (Exception ex) when (ex is (IOException or UnauthorizedAccessException))
                            {
                                // The save itself is still safe without a new backup.
                                Log(LogSeverity.Error, $"The backup of {path} could not be updated: {ex.Message}");
                            }
                        }
                        else
                        {
                            // These are somebody's settings that were never loaded.  If this fails so does the save.
                            string kept = GetKeptPath(path);
                            File.Copy(path, kept);
                            Log(LogSeverity.Warning, $"{path} already had settings in it that weren't loaded. They were kept as {kept}.");
                        }
                    }

                    Replace(temp, path);
                    _knownFiles.Add(path);
                }
                finally
                {
                    DeleteTemp(temp);
                }
            }
        }

        /// <summary>
        /// Reads a file, retrying in case it's only briefly unavailable.
        /// </summary>
        /// <returns>Why the file couldn't be read, or null if it was read or doesn't exist.</returns>
        private static Exception? TryRead<T>(JsonFileService fs, string path, int retries, out T? settings) where T : class
        {
            settings = null;

            for (int i = 0; ; i++)
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        return null;
                    }

                    settings = fs.Read<T>(path);

                    // The file's there, so no settings means the contents are the JSON literal null.
                    return settings == null ? new JsonException("The file does not contain any settings.") : null;
                }
                catch (Exception ex)
                {
                    if (i >= retries)
                    {
                        return ex;
                    }
                }

                Thread.Sleep(250);
            }
        }

        /// <summary>
        /// Renames a file, if it exists, so that it's kept but no longer used.
        /// </summary>
        private static void SetAside(string path)
        {
            if (File.Exists(path))
            {
                string kept = GetKeptPath(path);
                File.Move(path, kept);
                Log(LogSeverity.Warning, $"{path} was kept as {kept}.");
            }
        }

        /// <summary>
        /// Replaces a file with a copy of another in one step.
        /// </summary>
        private static void ReplaceWithCopy(string source, string destination)
        {
            string temp = GetTempPath(destination);

            try
            {
                File.Copy(source, temp);
                Replace(temp, destination);
            }
            finally
            {
                DeleteTemp(temp);
            }
        }

        /// <summary>
        /// Moves a finished temporary file into place, retrying in case a virus scanner or sync client has
        /// the destination open.
        /// </summary>
        private static void Replace(string temp, string destination)
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    File.Move(temp, destination, true);
                    return;
                }
                catch (Exception ex) when (i < 4 && ex is (IOException or UnauthorizedAccessException))
                {
                    Thread.Sleep(100);
                }
            }
        }

        /// <summary>
        /// Removes a temporary file if it wasn't moved into place.
        /// </summary>
        private static void DeleteTemp(string temp)
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is (IOException or UnauthorizedAccessException))
            {
                Log(LogSeverity.Error, ex.Message);
            }
        }

        /// <summary>
        /// Logs a message if there's an application, which the logger requires.  Logging must never be what stops
        /// settings from being recovered.
        /// </summary>
        private static void Log(LogSeverity severity, string message)
        {
            if (Application.Current != null)
            {
                Logger.Log(severity, message);
            }
        }

        private static string GetPath(JsonFileService fs, string fileName) => Path.GetFullPath(Path.Combine(fs.FolderPath, fileName));

        private static string GetTempPath(string path) => $"{path}.{Guid.NewGuid():N}.tmp";

        /// <summary>
        /// A name in the same folder that isn't in use, e.g. AppSettings.json.kept-20260131-134500.
        /// </summary>
        private static string GetKeptPath(string path)
        {
            string kept = $"{path}.kept-{DateTime.Now:yyyyMMdd-HHmmss}";
            string result = kept;

            for (int i = 2; File.Exists(result); i++)
            {
                result = $"{kept}-{i}";
            }

            return result;
        }

        /// <summary>
        /// The default for <see cref="Prompt"/>.
        /// </summary>
        /// <remarks>
        /// This doesn't use the themed message box because that's a WPF window.  At startup it would be the only one,
        /// and closing it would shut down the app.
        /// </remarks>
        private static SettingsRecoveryChoice ShowPrompt(SettingsReadFailure failure)
        {
            string app = Application.Current?.GetType().Assembly.GetName().Name ?? "The application";
            string problem = failure.Error == null
                ? $"{app} could not find your settings file, but there is a backup of it:\n\n{failure.Path}"
                : $"{app} could not read your settings file:\n\n{failure.Path}\n\n{failure.Error.Message}\n\nNothing has been changed.";

            if (failure.IsInaccessible)
            {
                var retry = System.Windows.MessageBox.Show($"{problem}\n\nAnother program may be using it.\n\nOK: Try again\nCancel: Close without changing anything",
                    "Settings Could Not Be Read", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.OK);

                return retry == MessageBoxResult.OK ? SettingsRecoveryChoice.Retry : SettingsRecoveryChoice.Close;
            }

            const string kept = "If you continue, the existing files are kept in the same folder under a new name.";

            if (failure.BackupDate != null)
            {
                return System.Windows.MessageBox.Show($"{problem}\n\nYes: Use the backup from {failure.BackupDate:g}\nNo: Start with default settings\nCancel: Close without changing anything\n\n{kept}",
                    "Settings Could Not Be Read", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Yes) switch
                {
                    MessageBoxResult.Yes => SettingsRecoveryChoice.UseBackup,
                    MessageBoxResult.No => SettingsRecoveryChoice.StartFresh,
                    _ => SettingsRecoveryChoice.Close
                };
            }

            var result = System.Windows.MessageBox.Show($"{problem}\n\nThere is no backup that can be used.\n\nYes: Start with default settings\nNo: Close without changing anything\n\n{kept}",
                "Settings Could Not Be Read", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

            return result == MessageBoxResult.Yes ? SettingsRecoveryChoice.StartFresh : SettingsRecoveryChoice.Close;
        }
    }
}
