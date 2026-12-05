/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace MusicVault;

internal static class FileAssociations
{
    private const string AppName = "Music Vault";
    private const string ProgId = "Mosaic.MusicVault.Audio";
    private const string ClassesPath = @"SOFTWARE\Classes";
    private const string CapabilitiesPath = @"SOFTWARE\ApexGate\MusicVault\Capabilities";
    private const string AssociationsPath = CapabilitiesPath + @"\FileAssociations";
    private const string RegisteredApplicationsPath = @"SOFTWARE\RegisteredApplications";
    private const uint AssociationChanged = 0x08000000;

    internal static string DefaultAppsUri => $"ms-settings:defaultapps?registeredAppMachine={Uri.EscapeDataString(AppName)}";

    internal static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static string[] ReadRegisteredExtensions()
    {
        using var machine = OpenMachineRegistry();
        using var associations = machine.OpenSubKey(AssociationsPath);
        return AudioFiles.SupportedExtensions.Where(extension => Equals(associations?.GetValue(extension), ProgId)).ToArray();
    }

    internal static void Register(IEnumerable<string> extensions)
    {
        if (!IsElevated())
        {
            throw new UnauthorizedAccessException("Run Music Vault as administrator to register audio formats.");
        }

        var executable = Environment.ProcessPath;
        if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            executable = Path.ChangeExtension(typeof(FileAssociations).Assembly.Location, ".exe");
        }
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("Music Vault's executable could not be found for file registration.");
        }

        using var machine = OpenMachineRegistry();
        var selected = extensions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        selected.IntersectWith(AudioFiles.SupportedExtensions);
        WriteRegistration(machine, executable, selected);
        SHChangeNotify(AssociationChanged, 0, 0, 0);
    }

    private static RegistryKey OpenMachineRegistry() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
        Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);

    private static void WriteRegistration(RegistryKey root, string executable, HashSet<string> selected)
    {
        using var capabilities = selected.Count > 0 ? root.CreateSubKey(CapabilitiesPath) : root.OpenSubKey(CapabilitiesPath, writable: true);
        using var associations = selected.Count > 0 ? root.CreateSubKey(AssociationsPath) : root.OpenSubKey(AssociationsPath, writable: true);
        if (selected.Count > 0)
        {
            using var handler = root.CreateSubKey($@"{ClassesPath}\{ProgId}");
            handler.SetValue(null, "Music Vault audio file", RegistryValueKind.String);
            using var icon = handler.CreateSubKey("DefaultIcon");
            icon.SetValue(null, $"\"{executable}\",0", RegistryValueKind.String);
            using var command = handler.CreateSubKey(@"shell\open\command");
            command.SetValue(null, $"\"{executable}\" \"%1\"", RegistryValueKind.String);

            capabilities!.SetValue("ApplicationName", AppName, RegistryValueKind.String);
            capabilities.SetValue("ApplicationDescription", "Play audio files with Music Vault.", RegistryValueKind.String);
        }

        foreach (var extension in AudioFiles.SupportedExtensions)
        {
            var openWithPath = $@"{ClassesPath}\{extension}\OpenWithProgids";
            if (selected.Contains(extension))
            {
                using var openWith = root.CreateSubKey(openWithPath);
                openWith.SetValue(ProgId, "", RegistryValueKind.String);
                associations!.SetValue(extension, ProgId, RegistryValueKind.String);
            }
            else
            {
                using var openWith = root.OpenSubKey(openWithPath, writable: true);
                openWith?.DeleteValue(ProgId, throwOnMissingValue: false);
                if (Equals(associations?.GetValue(extension), ProgId))
                {
                    associations!.DeleteValue(extension, throwOnMissingValue: false);
                }
            }
        }

        // Keep the handler available for users who previously chose it as their default.
        if (selected.Count > 0)
        {
            using var applications = root.CreateSubKey(RegisteredApplicationsPath);
            applications.SetValue(AppName, CapabilitiesPath, RegistryValueKind.String);
        }
        else
        {
            using var applications = root.OpenSubKey(RegisteredApplicationsPath, writable: true);
            if (Equals(applications?.GetValue(AppName), CapabilitiesPath))
            {
                applications!.DeleteValue(AppName, throwOnMissingValue: false);
            }
        }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHChangeNotify(uint eventId, uint flags, nint firstItem, nint secondItem);
}
