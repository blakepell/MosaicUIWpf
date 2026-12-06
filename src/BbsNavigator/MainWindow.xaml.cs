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
using Argus.Memory;
using BbsNavigator.Common;
using BbsNavigator.Models;
using BbsNavigator.Views;
using Mosaic.UI.Wpf;
using Mosaic.UI.Wpf.AvalonDock;
using Mosaic.UI.Wpf.AvalonDock.Layout;
using Mosaic.UI.Wpf.Themes;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Mosaic.UI.Wpf.Controls;
using Mosaic.UI.Wpf.Controls.Scripting;
using DocumentClosedEventArgs = Mosaic.UI.Wpf.AvalonDock.DocumentClosedEventArgs;

namespace BbsNavigator
{
    /// <summary>
    /// Hosts the BBS directory and docked terminal documents.
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly Dictionary<string, LayoutDocument> _documents = new();
        private readonly Dictionary<Guid, MessageComposerWindow> _composers = new();
        private readonly BbsFavoriteOrganizer _favoriteOrganizer;
        private string? _credentialEncryptionPassphrase;
        private LayoutDocument? _userGuideDocument;
        private LayoutDocument? _bigListDocument;
        private LayoutDocument? _scriptEditorDocument;
        private readonly Dictionary<Guid, LayoutDocument> _onConnectedEventDocuments = new();
        private readonly Dictionary<Guid, LayoutMarkdownEditor> _notesDocuments = new();
        private PanelScriptCommands? _panels;
        private bool _shutdownStarted;
        private bool _shutdownComplete;
        private bool _isFullScreen;
        private bool _directoryWasVisible;
        private WindowState _restoreWindowState;
        private WindowStyle _restoreWindowStyle;
        private ResizeMode _restoreResizeMode;
        private AppSettings Settings { get; }

        /// <summary>
        /// Initializes the main application window.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            _userGuideDocument = InitialUserGuideDocument;
            Settings = AppServices.GetRequiredService<AppSettings>();
            _favoriteOrganizer = BbsFavoriteOrganizer.Attach(Settings, Dispatcher);
            DataContext = Settings;
            SettingsAnchorable.ToggleAutoHide();
            ThemeManager.ThemeChanged += ThemeManager_OnThemeChanged;
            UpdateThemeMenuChecks(Settings.Theme);
            CommandBindings.Add(new CommandBinding(ApplicationCommands.New, AddBbs_OnClick));
            InputBindings.Add(new KeyBinding(ApplicationCommands.New, Key.N, ModifierKeys.Control));
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Help, UserGuide_OnClick));
#if DEBUG
            var debugMenu = new MenuItem()
            {
                Header = "_Debug"
            };

            debugMenu.Click += (sender, args) =>
            {
                foreach (var profile in Settings.BbsProfiles)
                {
                    profile.TerminalDisplayMode = BbsTerminalDisplayMode.Responsive;
                }
            };

            HelpMenuItem.Items.Insert(1, debugMenu);
#endif
        }

        private BbsProfile? SelectedProfile => BbsTree.SelectedItem as BbsProfile;

        private void MainWindow_OnActivated(object? sender, EventArgs e)
        {
            if (ActiveTerminal is not { } terminal)
            {
                return;
            }

            Dispatcher.BeginInvoke(terminal.FocusTerminal, DispatcherPriority.Input);
        }

        private void MainWindow_OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Alt combinations arrive as Key.System with the real key in SystemKey, so comparing
            // against Key.Enter alone never matched and there was no way back out of full screen.
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
            {
                ToggleFullScreen();
                e.Handled = true;
            }
        }

        private async void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
        {
            if (Application.Current is App app)
            {
                await app.LoadBbsProfilesAsync(Settings);
            }

            if (!Settings.HasPromptedForBigListImport)
            {
                Settings.HasPromptedForBigListImport = true;
                MessageBoxResult result = Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    "Welcome to BBS Navigator! Would you like to import the BBS Big List?\n\n" +
                    "Choose No to keep the initial directory entries. You can import the list later from Directory → Import Big List.",
                    "BBS Navigator",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    ImportBigList(interactive: true);
                }
            }

            if (BbsTree.Items.Count > 0)
            {
                BbsTree.Focus();
            }
        }

        private void ThemeManager_OnThemeChanged(object? sender, MosaicThemeMode e)
        {
            DockingManager.Theme = new Mosaic.UI.Wpf.AvalonDock.Themes.MosaicTheme();
            Settings.Theme = e;
            UpdateThemeMenuChecks(e);
        }

        /// <summary>
        /// Cycles the title bar theme button through the four themes the client ships with:
        /// Blue (the default) to Light to Dark to Black and back to Blue.
        /// </summary>
        private void ToggleTheme_OnClick(object sender, RoutedEventArgs e)
        {
            var themeManager = AppServices.GetRequiredService<ThemeManager>();

            themeManager.Theme = themeManager.Theme switch
            {
                MosaicThemeMode.Blue => MosaicThemeMode.Light,
                MosaicThemeMode.Light => MosaicThemeMode.Dark,
                MosaicThemeMode.Dark => MosaicThemeMode.Black,
                _ => MosaicThemeMode.Blue
            };
        }

        private void LightTheme_OnClick(object sender, RoutedEventArgs e)
        {
            SetTheme(MosaicThemeMode.Light);
        }

        private void DarkTheme_OnClick(object sender, RoutedEventArgs e)
        {
            SetTheme(MosaicThemeMode.Dark);
        }

        private void BlackTheme_OnClick(object sender, RoutedEventArgs e)
        {
            SetTheme(MosaicThemeMode.Black);
        }

        private void BlueTheme_OnClick(object sender, RoutedEventArgs e)
        {
            SetTheme(MosaicThemeMode.Blue);
        }

        /// <summary>
        /// Applies one of the themes exposed by the Setup menu.
        /// </summary>
        private static void SetTheme(MosaicThemeMode theme)
        {
            AppServices.GetRequiredService<ThemeManager>().Theme = theme;
        }

        /// <summary>
        /// Keeps the Theme submenu's check marks synchronized with the active Mosaic theme.
        /// </summary>
        private void UpdateThemeMenuChecks(MosaicThemeMode theme)
        {
            LightThemeMenuItem.IsChecked = theme == MosaicThemeMode.Light;
            DarkThemeMenuItem.IsChecked = theme == MosaicThemeMode.Dark;
            BlackThemeMenuItem.IsChecked = theme == MosaicThemeMode.Black;
            BlueThemeMenuItem.IsChecked = theme == MosaicThemeMode.Blue;
        }

        private async void BbsTree_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // A double-click on the credential badge is meant for the badge, not a connect.
            if (e.OriginalSource is FrameworkElement { Name: "CredentialBadge" })
            {
                return;
            }

            if (SelectedProfile is { } profile)
            {
                e.Handled = true;
                await ConnectAsync(profile);
            }
        }

        /// <summary>
        /// Opens a session using the profile's preferred transport: Telnet when the profile
        /// publishes a Telnet port, and SSH for a board that offers SSH alone.
        /// </summary>
        /// <param name="profile">The BBS being connected to.</param>
        private async Task ConnectAsync(BbsProfile profile)
        {
            if (profile.CanConnectTelnet)
            {
                OpenProfile(profile);
                return;
            }

            if (profile.CanConnectSsh)
            {
                await ConnectSshAsync(profile);
            }
        }

        private async void EditCredentials_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is not { } profile)
            {
                return;
            }

            string? passphrase = await GetCredentialEncryptionPassphraseAsync();
            if (passphrase == null)
            {
                return;
            }

            BbsCredentials? credentials = null;
            if (profile.HasCredentials)
            {
                credentials = await DecryptCredentialsAsync(profile, passphrase);
                if (credentials == null)
                {
                    ShowCredentialDecryptionWarning();
                    return;
                }
            }

            new CredentialEditorWindow(
                profile,
                passphrase,
                credentials?.UserName ?? string.Empty,
                credentials?.Password ?? string.Empty)
            {
                Owner = this
            }.ShowDialog();
        }

        /// <summary>
        /// Gets the cached application-wide credential passphrase, configuring or unlocking it when needed.
        /// </summary>
        /// <returns>The unlocked passphrase, or <see langword="null"/> when the user cancels.</returns>
        private async Task<string?> GetCredentialEncryptionPassphraseAsync()
        {
            if (!string.IsNullOrEmpty(_credentialEncryptionPassphrase))
            {
                return _credentialEncryptionPassphrase;
            }

            bool isConfiguration = string.IsNullOrWhiteSpace(Settings.CredentialEncryptionVerifier);

            while (true)
            {
                var dialog = new CredentialPassphraseWindow(isConfiguration) { Owner = this };
                if (dialog.ShowDialog() != true)
                {
                    return null;
                }

                string passphrase = dialog.Passphrase;
                if (isConfiguration)
                {
                    Settings.CredentialEncryptionVerifier = await Task.Run(
                        () => CredentialProtector.CreatePassphraseVerifier(passphrase));
                    _credentialEncryptionPassphrase = passphrase;
                    return passphrase;
                }

                string verifier = Settings.CredentialEncryptionVerifier!;
                bool isValid = await Task.Run(
                    () => CredentialProtector.VerifyPassphrase(verifier, passphrase));
                if (isValid)
                {
                    _credentialEncryptionPassphrase = passphrase;
                    return passphrase;
                }

                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    "The app-wide passphrase is incorrect. Check it and try again.",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private async void ViewCredentials_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is not { HasCredentials: true } profile)
            {
                return;
            }

            string? passphrase = await GetCredentialEncryptionPassphraseAsync();
            if (passphrase == null)
            {
                return;
            }

            BbsCredentials? credentials = await DecryptCredentialsAsync(profile, passphrase);
            if (credentials == null)
            {
                ShowCredentialDecryptionWarning();
                return;
            }

            new CredentialViewerWindow(profile, credentials) { Owner = this }.ShowDialog();
        }

        private void CredentialBadge_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ViewCredentials_OnClick(sender, e);
        }

        private static Task<BbsCredentials?> DecryptCredentialsAsync(BbsProfile profile, string passphrase)
        {
            return Task.Run(() =>
                !string.IsNullOrWhiteSpace(profile.EncryptedCredentials) &&
                CredentialProtector.TryUnprotect(profile.EncryptedCredentials, passphrase, out BbsCredentials? credentials)
                    ? credentials
                    : null);
        }

        private static void ShowCredentialDecryptionWarning()
        {
            Mosaic.UI.Wpf.Controls.MessageBox.Show(
                "The credentials could not be decrypted with the unlocked app-wide passphrase.",
                "BBS Navigator",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private void ToggleFavorite_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is { } profile)
            {
                profile.Favorite = !profile.Favorite;
            }
        }

        /// <summary>
        /// Resolves the BBS profile represented by a directory context-menu item.
        /// </summary>
        private static BbsProfile? GetContextProfile(object sender)
        {
            return (sender as FrameworkElement)?.DataContext as BbsProfile;
        }

        private async void ConnectSelected_OnClick(object sender, RoutedEventArgs e)
        {
            if (SelectedProfile is { } profile)
            {
                await ConnectAsync(profile);
            }
        }

        private async void DisconnectSelected_OnClick(object sender, RoutedEventArgs e)
        {
            LayoutDocument? document = DockingManager.Layout?.ActiveContent as LayoutDocument;
            if (document?.Content is BbsTerminalView terminal)
            {
                await terminal.DisposeAsync();
                document.Close();
            }
        }

        /// <summary>
        /// Opens (or re-activates) a session document for the profile.
        /// </summary>
        /// <param name="profile">The BBS to connect to.</param>
        /// <param name="transport">The protocol the session runs over.</param>
        /// <param name="credentials">The login used for SSH sessions; ignored for Telnet.</param>
        private void OpenProfile(BbsProfile profile, BbsTransport transport = BbsTransport.Telnet, BbsCredentials? credentials = null)
        {
            string key = GetDocumentKey(profile, transport);

            if (_documents.TryGetValue(key, out LayoutDocument? existing))
            {
                existing.IsActive = true;
                return;
            }

            Func<Task<BbsCredentials?>> credentialProvider = () => ResolveSavedCredentialsAsync(profile);
            var terminal = new BbsTerminalView(profile, Settings, transport, credentials, credentialProvider);
            terminal.EditDetailsRequested += (_, _) => EditBbs(profile);
            terminal.EditAliasesRequested += EditAliases_OnClick;
            terminal.EditTriggersRequested += EditTriggers_OnClick;
            terminal.EditOnConnectedEventRequested += EditOnConnectedEvent_OnClick;
            terminal.EditNotesRequested += EditNotes_OnClick;
            terminal.ConfigureScriptEnvironment = RegisterScriptObjects;
            string title = transport == BbsTransport.Ssh ? $"{profile.Name} (SSH)" : profile.Name;
            LayoutDocument document = DockingManager.Add(terminal, title, activate: true, canClose: true);
            document.ContentId = $"bbs-{profile.Id:N}-{transport}";
            _documents[key] = document;
            RecentConnections.Record(Settings, profile);
        }

        /// <summary>
        /// Rebuilds the File -> Recent Connections submenu from the saved recent list.
        /// </summary>
        private void RecentConnections_OnSubmenuOpened(object sender, RoutedEventArgs e)
        {
            RecentConnectionsMenuItem.Items.Clear();
            List<BbsProfile> profiles = RecentConnections.Resolve(Settings);

            if (profiles.Count == 0)
            {
                RecentConnectionsMenuItem.Items.Add(new MenuItem { Header = "(None)", IsEnabled = false });
                return;
            }

            for (int i = 0; i < profiles.Count; i++)
            {
                BbsProfile profile = profiles[i];

                // The access key digit runs 1-9 and then 0, and underscores in the BBS name are
                // escaped so they are not swallowed as access keys of their own.
                string accessKey = i == 9 ? "1_0" : $"_{i + 1}";
                var item = new MenuItem
                {
                    Header = $"{accessKey} {profile.Name.Replace("_", "__")}",
                    ToolTip = profile.Host,
                    Tag = profile,
                    IsEnabled = profile.CanConnectTelnet || profile.CanConnectSsh
                };

                item.Click += RecentConnection_OnClick;
                RecentConnectionsMenuItem.Items.Add(item);
            }
        }

        private async void RecentConnection_OnClick(object sender, RoutedEventArgs e)
        {
            if ((sender as MenuItem)?.Tag is BbsProfile profile)
            {
                await ConnectAsync(profile);
            }
        }

        /// <summary>
        /// Builds the key that identifies one open session: a profile may have a Telnet and an
        /// SSH document open at the same time.
        /// </summary>
        private static string GetDocumentKey(BbsProfile profile, BbsTransport transport)
        {
            return $"{profile.Id:N}-{transport}";
        }

        /// <summary>
        /// Returns the open session documents for a profile across both transports.
        /// </summary>
        private List<LayoutDocument> GetDocuments(BbsProfile profile)
        {
            var matches = new List<LayoutDocument>();

            foreach (BbsTransport transport in Enum.GetValues<BbsTransport>())
            {
                if (_documents.TryGetValue(GetDocumentKey(profile, transport), out LayoutDocument? document))
                {
                    matches.Add(document);
                }
            }

            return matches;
        }

        private void ConnectBbs_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is { CanConnectTelnet: true } profile)
            {
                OpenProfile(profile);
            }
        }

        private async void ConnectBbsSsh_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is not { CanConnectSsh: true } profile)
            {
                return;
            }

            await ConnectSshAsync(profile);
        }

        /// <summary>
        /// Resolves a login and opens an SSH session for the profile.
        /// </summary>
        /// <param name="profile">The BBS being connected to.</param>
        private async Task ConnectSshAsync(BbsProfile profile)
        {
            BbsCredentials? credentials = await ResolveSshCredentialsAsync(profile);

            if (credentials != null)
            {
                OpenProfile(profile, BbsTransport.Ssh, credentials);
            }
        }

        /// <summary>
        /// Produces the login an SSH session needs, preferring the profile's stored credentials
        /// and falling back to a one-time prompt.
        /// </summary>
        /// <param name="profile">The BBS being connected to.</param>
        /// <returns>The credentials, or <see langword="null"/> when the user cancels.</returns>
        private async Task<BbsCredentials?> ResolveSshCredentialsAsync(BbsProfile profile)
        {
            if (profile.HasCredentials)
            {
                string? passphrase = await GetCredentialEncryptionPassphraseAsync();
                if (passphrase == null)
                {
                    return null;
                }

                BbsCredentials? stored = await DecryptCredentialsAsync(profile, passphrase);
                if (stored == null)
                {
                    ShowCredentialDecryptionWarning();
                    return null;
                }

                return ApplyProfileCertificate(profile, stored);
            }

            var dialog = new SshLoginWindow(profile) { Owner = this };

            if (dialog.ShowDialog() != true)
            {
                return null;
            }

            // The certificate belongs to the BBS rather than the session, so a change made in
            // the login dialog is written back to the profile.
            string keyFile = dialog.KeyFile.Trim();

            if (!string.Equals(profile.SshKeyFile, keyFile, StringComparison.OrdinalIgnoreCase))
            {
                profile.SshKeyFile = keyFile;
            }

            return dialog.Credentials;
        }

        /// <summary>
        /// Attaches the profile's certificate to a stored login, prompting for the key
        /// passphrase when the key is encrypted.
        /// </summary>
        /// <param name="profile">The BBS being connected to.</param>
        /// <param name="credentials">The decrypted login.</param>
        /// <returns>
        /// The login to connect with, or <see langword="null"/> when the user cancels the
        /// certificate passphrase prompt.
        /// </returns>
        private BbsCredentials? ApplyProfileCertificate(BbsProfile profile, BbsCredentials credentials)
        {
            if (!profile.HasSshKeyFile)
            {
                return credentials;
            }

            string keyFile = profile.SshKeyFile.Trim();

            if (!File.Exists(keyFile))
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The SSH certificate for ‘{profile.Name}’ could not be found:" +
                    Environment.NewLine + Environment.NewLine + keyFile + Environment.NewLine + Environment.NewLine +
                    "Edit the BBS details to choose another certificate.",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return null;
            }

            string? keyPassphrase = credentials.KeyPassphrase;

            if (string.IsNullOrEmpty(keyPassphrase) && SshKeyFileInspector.IsEncrypted(keyFile))
            {
                var passphraseWindow = new SshKeyPassphraseWindow(keyFile) { Owner = this };

                if (passphraseWindow.ShowDialog() != true)
                {
                    return null;
                }

                keyPassphrase = passphraseWindow.Passphrase;
            }

            return credentials with { KeyFile = keyFile, KeyPassphrase = keyPassphrase };
        }

        /// <summary>
        /// Unlocks and decrypts credentials for terminal login actions.
        /// </summary>
        private async Task<BbsCredentials?> ResolveSavedCredentialsAsync(BbsProfile profile)
        {
            if (!profile.HasCredentials)
            {
                return null;
            }

            string? passphrase = await GetCredentialEncryptionPassphraseAsync();
            if (passphrase == null)
            {
                return null;
            }

            BbsCredentials? credentials = await DecryptCredentialsAsync(profile, passphrase);
            if (credentials == null)
            {
                ShowCredentialDecryptionWarning();
            }

            return credentials;
        }

        private void AddBbs_OnClick(object sender, RoutedEventArgs e)
        {
            var editor = new BbsEditorWindow { Owner = this };
            if (editor.ShowDialog() == true)
            {
                Settings.BbsProfiles.Add(editor.Profile);
            }
        }

        private void ImportBbsList_OnClick(object sender, RoutedEventArgs e)
        {
            string[]? fileNames = WpfUtilities.OpenFilesRequest(
                "Import BBS List",
                "CSV files (*.csv)|*.csv|All files (*.*)|*.*");

            if (fileNames == null || fileNames.Length == 0)
            {
                return;
            }

            int importedCount = 0;
            int updatedCount = 0;
            int skippedCount = 0;
            int duplicateCount = 0;
            var errors = new List<string>();

            // Track host/port endpoints that already exist so imports refresh them instead of creating duplicates.
            Dictionary<string, BbsProfile> existingEndpoints = BuildExistingEndpointSet();

            foreach (string fileName in fileNames)
            {
                try
                {
                    BbsListImportResult result = BbsListCsvImporter.Import(fileName);
                    AddUniqueProfiles(result.Profiles, existingEndpoints, ref importedCount, ref updatedCount, ref duplicateCount);
                    skippedCount += result.SkippedCount;
                }
                catch (Exception ex)
                {
                    errors.Add($"{Path.GetFileName(fileName)}: {ex.Message}");
                }
            }

            string summary = BuildImportSummary(importedCount, updatedCount, skippedCount, duplicateCount);
            if (errors.Count > 0)
            {
                summary += $"\n\nCould not import:\n{string.Join("\n", errors)}";
            }

            Mosaic.UI.Wpf.Controls.MessageBox.Show(
                summary,
                "Import BBS List",
                MessageBoxButton.OK,
                errors.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void ImportBigList_OnClick(object sender, RoutedEventArgs e)
        {
            ImportBigList(interactive: true);
        }

        /// <summary>
        /// Opens the bundled Big List in a document where it can be filtered, edited and saved.
        /// </summary>
        private void BrowseBigList_OnClick(object sender, RoutedEventArgs e)
        {
            if (_bigListDocument != null)
            {
                _bigListDocument.IsActive = true;
                return;
            }

            var view = new BigListView();
            _bigListDocument = DockingManager.Add(view, "Big List", activate: true, canClose: true);
            _bigListDocument.ContentId = "big-list";
        }

        /// <summary>
        /// Imports every BBS entry from the bundled <c>Assets\bbslist.csv</c> resource, skipping
        /// any host/port that already exists in the directory.
        /// </summary>
        /// <param name="interactive">When <see langword="true"/>, a summary dialog is shown afterward.</param>
        private void ImportBigList(bool interactive)
        {
            int importedCount = 0;
            int updatedCount = 0;
            int duplicateCount = 0;
            int skippedCount = 0;

            try
            {
                var resourceUri = new Uri("pack://application:,,,/Assets/bbslist.csv", UriKind.Absolute);
                System.Windows.Resources.StreamResourceInfo? resource = Application.GetResourceStream(resourceUri);
                if (resource == null)
                {
                    throw new FileNotFoundException("The bundled BBS list resource could not be found.");
                }

                Dictionary<string, BbsProfile> existingEndpoints = BuildExistingEndpointSet();
                using (Stream stream = resource.Stream)
                {
                    BbsListImportResult result = BbsListCsvImporter.Import(stream);
                    AddUniqueProfiles(result.Profiles, existingEndpoints, ref importedCount, ref updatedCount, ref duplicateCount);
                    skippedCount = result.SkippedCount;
                }
            }
            catch (Exception ex)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The Big List could not be imported.\n\n{ex.Message}",
                    "Import Big List",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            if (interactive)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    BuildImportSummary(importedCount, updatedCount, skippedCount, duplicateCount),
                    "Import Big List",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        /// <summary>
        /// Builds a case-insensitive map of the host/port endpoints already present in the directory.
        /// </summary>
        private Dictionary<string, BbsProfile> BuildExistingEndpointSet()
        {
            var map = new Dictionary<string, BbsProfile>(StringComparer.OrdinalIgnoreCase);

            foreach (BbsProfile profile in Settings.BbsProfiles)
            {
                map[GetEndpointKey(profile)] = profile;
            }

            return map;
        }

        /// <summary>
        /// Adds profiles whose host/port endpoint is not already present. Profiles that already exist have
        /// their imported fields refreshed when the incoming values differ.
        /// </summary>
        private void AddUniqueProfiles(
            IReadOnlyList<BbsProfile> profiles,
            Dictionary<string, BbsProfile> existingEndpoints,
            ref int importedCount,
            ref int updatedCount,
            ref int duplicateCount)
        {
            foreach (BbsProfile profile in profiles)
            {
                string key = GetEndpointKey(profile);

                if (existingEndpoints.TryGetValue(key, out BbsProfile? existing))
                {
                    if (UpdateImportedFields(existing, profile))
                    {
                        updatedCount++;
                    }
                    else
                    {
                        duplicateCount++;
                    }

                    continue;
                }

                existingEndpoints.Add(key, profile);
                Settings.BbsProfiles.Add(profile);
                importedCount++;
            }
        }

        /// <summary>
        /// Copies the fields carried by an import onto an existing profile when they differ.
        /// </summary>
        /// <param name="existing">The profile already present in the directory.</param>
        /// <param name="imported">The profile produced by the import.</param>
        /// <returns><see langword="true"/> when at least one field changed; otherwise, <see langword="false"/>.</returns>
        private static bool UpdateImportedFields(BbsProfile existing, BbsProfile imported)
        {
            bool changed = false;

            if (!string.Equals(existing.Name, imported.Name, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(imported.Name))
            {
                existing.Name = imported.Name;
                changed = true;
            }

            if (existing.SshPort != imported.SshPort)
            {
                existing.SshPort = imported.SshPort;
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Formats the standard import result summary message.
        /// </summary>
        private static string BuildImportSummary(int importedCount, int updatedCount, int skippedCount, int duplicateCount)
        {
            string summary = $"Imported {importedCount:N0} BBS profile{(importedCount == 1 ? string.Empty : "s")}.";
            if (updatedCount > 0)
            {
                summary += $"\nUpdated {updatedCount:N0} existing profile{(updatedCount == 1 ? string.Empty : "s")} with changed values.";
            }

            if (skippedCount > 0)
            {
                summary += $"\nSkipped {skippedCount:N0} row{(skippedCount == 1 ? string.Empty : "s")} without a usable Telnet endpoint.";
            }

            if (duplicateCount > 0)
            {
                summary += $"\nSkipped {duplicateCount:N0} unchanged duplicate{(duplicateCount == 1 ? string.Empty : "s")} that already exist in the directory.";
            }

            return summary;
        }

        /// <summary>
        /// Builds a case-insensitive host/port key used to detect duplicate BBS profiles.
        /// </summary>
        private static string GetEndpointKey(BbsProfile profile)
        {
            return $"{profile.Host?.Trim()}:{profile.Port}";
        }

        private void EditBbs_OnClick(object sender, RoutedEventArgs e)
        {
            BbsProfile? profile = SelectedProfile;
            if (profile == null)
            {
                ShowNoProfileSelectedMessage("edit");
                return;
            }

            EditBbs(profile);
        }

        private void EditBbsDetails_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is { } profile)
            {
                EditBbs(profile);
            }
        }

        /// <summary>
        /// Opens the selected board's trigger list.
        /// </summary>
        /// <param name="sender">The menu item.</param>
        /// <param name="e">The routed event arguments.</param>
        private void EditTriggers_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is { } profile)
            {
                new TriggerListWindow(profile, RegisterScriptObjects) { Owner = this }.ShowDialog();
            }
        }

        private void EditAliases_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is { } profile)
            {
                new AliasListWindow(profile, RegisterScriptObjects) { Owner = this }.ShowDialog();
            }
        }

        private void EditOnConnectedEvent_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is not { } profile)
            {
                return;
            }

            if (_onConnectedEventDocuments.TryGetValue(profile.Id, out var existing))
            {
                existing.IsActive = true;
                return;
            }

            var environment = new ScriptEnvironment();
            RegisterScriptObjects(environment);
            environment.RegisterCompletionType("term", typeof(TerminalScriptCommands));
            var editor = new ScriptEditorControl
            {
                Environment = environment,
                SaveObject = profile,
                SaveToProperty = nameof(BbsProfile.OnConnectedEvent),
                Text = profile.OnConnectedEvent ?? string.Empty
            };
            editor.MarkSaved();

            var document = DockingManager.Add(editor, $"{profile.Name} – OnConnectedEvent", activate: true, canClose: true);
            document.ContentId = $"on-connected-event:{profile.Id}";
            _onConnectedEventDocuments.Add(profile.Id, document);
        }

        private void EditNotes_OnClick(object sender, RoutedEventArgs e)
        {
            if (GetContextProfile(sender) is not { } profile)
            {
                return;
            }

            if (_notesDocuments.TryGetValue(profile.Id, out var existing))
            {
                existing.IsActive = true;
                return;
            }

            var document = new LayoutMarkdownEditor($"{profile.Name} – Notes")
            {
                SaveObject = profile,
                SaveToProperty = nameof(BbsProfile.Notes),
                Text = profile.Notes ?? string.Empty,
                ContentId = $"notes:{profile.Id}",
                CanClose = true
            };
            document.IsModified = false;

            var pane = DockingManager.Layout?.LastFocusedDocument?.Parent as LayoutDocumentPane
                ?? DockingManager.Layout?.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault();
            if (pane is null)
            {
                return;
            }

            pane.Children.Add(document);
            document.IsActive = true;
            _notesDocuments.Add(profile.Id, document);
        }

        private void EditBbs(BbsProfile profile)
        {
            var editor = new BbsEditorWindow(profile) { Owner = this };
            if (editor.ShowDialog() != true)
            {
                return;
            }

            bool hostChanged = !string.Equals(profile.Host, editor.Profile.Host, StringComparison.OrdinalIgnoreCase);
            bool telnetEndpointChanged = hostChanged || profile.Port != editor.Profile.Port;
            bool sshEndpointChanged = hostChanged || profile.SshPort != editor.Profile.SshPort;
            bool terminalConfigurationChanged =
                profile.TerminalEncoding != editor.Profile.TerminalEncoding ||
                profile.TerminalEmulation != editor.Profile.TerminalEmulation ||
                profile.TerminalDisplayMode != editor.Profile.TerminalDisplayMode ||
                profile.UseCp437Font != editor.Profile.UseCp437Font ||
                !string.Equals(profile.TerminalType, editor.Profile.TerminalType, StringComparison.OrdinalIgnoreCase);
            profile.Name = editor.Profile.Name;
            profile.Host = editor.Profile.Host;
            profile.Port = editor.Profile.Port;
            profile.SshPort = editor.Profile.SshPort;
            profile.SshKeyFile = editor.Profile.SshKeyFile;
            profile.Description = editor.Profile.Description;
            profile.AutoReconnect = editor.Profile.AutoReconnect;
            profile.LocalEcho = editor.Profile.LocalEcho;
            profile.BackspaceSendsDelete = editor.Profile.BackspaceSendsDelete;
            profile.TerminalEncoding = editor.Profile.TerminalEncoding;
            profile.TerminalEmulation = editor.Profile.TerminalEmulation;
            profile.TerminalDisplayMode = editor.Profile.TerminalDisplayMode;
            profile.UseCp437Font = editor.Profile.UseCp437Font;
            profile.TerminalType = editor.Profile.TerminalType.Trim();
            profile.DoorwayMode = editor.Profile.DoorwayMode;
            profile.NumericKeypadNavigation = editor.Profile.NumericKeypadNavigation;
            profile.CaptureSession = editor.Profile.CaptureSession;
            profile.AliasesEnabled = editor.Profile.AliasesEnabled;
            profile.AutoLogin = editor.Profile.AutoLogin;
            profile.LoginMacro = editor.Profile.LoginMacro;
            profile.UseLoginSequence = editor.Profile.UseLoginSequence;
            profile.LoginSteps = editor.Profile.LoginSteps;
            profile.PasteCharacterDelayOverride = editor.Profile.PasteCharacterDelayOverride;
            profile.PasteLineDelayMilliseconds = editor.Profile.PasteLineDelayMilliseconds;

            foreach (LayoutDocument document in GetDocuments(profile))
            {
                if (document.Content is not BbsTerminalView terminal)
                {
                    continue;
                }

                bool isSsh = terminal.Transport == BbsTransport.Ssh;

                if (terminalConfigurationChanged || (isSsh ? sshEndpointChanged : telnetEndpointChanged))
                {
                    document.Close();
                }
                else
                {
                    document.Title = isSsh ? $"{profile.Name} (SSH)" : profile.Name;
                }
            }
        }

        private void RemoveBbs_OnClick(object sender, RoutedEventArgs e)
        {
            BbsProfile? profile = SelectedProfile;
            if (profile == null)
            {
                ShowNoProfileSelectedMessage("remove");
                return;
            }

            MessageBoxResult result = Mosaic.UI.Wpf.Controls.MessageBox.Show(
                $"Remove ‘{profile.Name}’ from the directory?",
                "BBS Navigator",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            foreach (LayoutDocument document in GetDocuments(profile))
            {
                document.Close();
            }

            Settings.BbsProfiles.Remove(profile);
            RecentConnections.Remove(Settings, profile);
        }

        private async void SortBbs_OnClick(object sender, RoutedEventArgs e)
        {
            var dialog = new BbsSortWindow { Owner = this };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            SortBbsButton.IsEnabled = false;
            try
            {
                if (Application.Current is App app)
                {
                    await app.LoadBbsProfilesAsync(Settings);
                }

                BbsProfile[] profiles = Settings.BbsProfiles.ToArray();
                BbsSortRule[] rules = dialog.Criteria
                    .Select(item => new BbsSortRule(item.Field, item.Direction))
                    .ToArray();
                BbsProfile[] sortedProfiles = await Task.Run(() => BbsProfileSorter.Sort(profiles, rules));
                Settings.BbsProfiles = new ObservableCollection<BbsProfile>(sortedProfiles);
            }
            catch (Exception ex)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The BBS directory could not be sorted.\n\n{ex.Message}",
                    "Sort BBS Directory",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                SortBbsButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// Returns the terminal in the active document tab, if any.
        /// </summary>
        private BbsTerminalView? ActiveTerminal =>
            (DockingManager.Layout?.ActiveContent as LayoutDocument)?.Content as BbsTerminalView;

        private void DockingManager_OnActiveContentChanged(object? sender, EventArgs e)
        {
            if (ActiveTerminal is not { } terminal)
            {
                return;
            }

            // Activating a tab is almost always followed by typing, so hand keyboard focus to the terminal.
            // ContextIdle runs after AvalonDock's own activation and focus restoration, which would
            // otherwise leave focus on the tab header. Inactive tabs are unloaded, so wait for the
            // terminal to rejoin the visual tree before focusing it.
            if (terminal.IsLoaded)
            {
                Dispatcher.BeginInvoke(terminal.FocusTerminal, DispatcherPriority.ContextIdle);
                return;
            }

            void OnLoaded(object loadedSender, RoutedEventArgs loadedArgs)
            {
                terminal.Loaded -= OnLoaded;

                if (ActiveTerminal == terminal)
                {
                    Dispatcher.BeginInvoke(terminal.FocusTerminal, DispatcherPriority.ContextIdle);
                }
            }

            terminal.Loaded += OnLoaded;
        }

        private async void UploadFile_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                await terminal.StartUploadAsync();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private async void DownloadFile_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                await terminal.StartDownloadAsync();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private void TerminalMenu_OnSubmenuOpened(object sender, RoutedEventArgs e)
        {
            // A local null (rather than clearing the value) keeps the item from inheriting the
            // window's AppSettings DataContext when no session is active.
            CaptureMenuItem.DataContext = ActiveTerminal?.Profile;
        }

        private void ToggleCapture_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                terminal.ToggleCapture();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private void StopSending_OnClick(object sender, RoutedEventArgs e) => ActiveTerminal?.StopSending();

        private void StopAliasScripts_OnClick(object sender, RoutedEventArgs e) => ActiveTerminal?.StopAliasScripts();

        private void ComposeMessage_OnClick(object sender, RoutedEventArgs e)
        {
            BbsProfile? profile = ActiveTerminal?.Profile ?? SelectedProfile;
            if (profile == null) { ShowNoProfileSelectedMessage("compose a message"); return; }
            if (_composers.TryGetValue(profile.Id, out var existing)) { existing.Activate(); return; }
            BbsTerminalView? FindTerminal() => ActiveTerminal?.Profile.Id == profile.Id && ActiveTerminal.IsConnected
                ? ActiveTerminal
                : GetDocuments(profile).Select(d => d.Content).OfType<BbsTerminalView>().FirstOrDefault(t => t.IsConnected);
            string folder = Settings.ApplicationDataFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Apps", "BBSNavigator");
            BbsTerminalView? sendingTerminal = null;
            var composer = new MessageComposerWindow(profile, folder, async (text, confirmed) =>
            {
                var terminal = FindTerminal();
                if (terminal == null)
                {
                    Mosaic.UI.Wpf.Controls.MessageBox.Show("Connect to this board and open its message editor before sending.", "Compose message");
                    return false;
                }
                sendingTerminal = terminal;
                try { return await terminal.SendPreparedTextAsync(text, true, confirmed); }
                finally { sendingTerminal = null; }
            }, () => sendingTerminal?.StopSending()) { Owner = this };
            _composers[profile.Id] = composer;
            composer.Closed += (_, _) => _composers.Remove(profile.Id);
            composer.Show();
        }

        private void ToggleDoorway_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                terminal.ToggleDoorwayMode();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private void ToggleKeypadNavigation_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                terminal.ToggleKeypadNavigation();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private void ToggleScrollbackLock_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                terminal.ToggleScrollbackLock();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private void SearchTerminal_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                terminal.SearchTerminal();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private async void SendLogin_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                await terminal.SendLoginAsync();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private async void SendUserName_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                await terminal.SendUserNameAsync();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private async void SendPassword_OnClick(object sender, RoutedEventArgs e)
        {
            if (ActiveTerminal is { } terminal)
            {
                await terminal.SendPasswordAsync();
            }
            else
            {
                ShowNoActiveSessionMessage();
            }
        }

        private void ToggleFullScreen_OnClick(object sender, RoutedEventArgs e) => ToggleFullScreen();

        private void ToggleFullScreen()
        {
            if (!_isFullScreen && ActiveTerminal == null)
            {
                ShowNoActiveSessionMessage();
                return;
            }

            if (!_isFullScreen)
            {
                _restoreWindowState = WindowState;
                _restoreWindowStyle = WindowStyle;
                _restoreResizeMode = ResizeMode;
                _directoryWasVisible = BbsDirectoryAnchorable.IsVisible;
                if (_directoryWasVisible)
                {
                    BbsDirectoryAnchorable.Hide();
                }

                TitleBarRow.Height = new GridLength(0);
                MenuRow.Height = new GridLength(0);
                WorkspaceBorder.Margin = new Thickness(0);
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Maximized;
                _isFullScreen = true;
            }
            else
            {
                WindowState = WindowState.Normal;
                WindowStyle = _restoreWindowStyle;
                ResizeMode = _restoreResizeMode;
                TitleBarRow.Height = new GridLength(36);
                MenuRow.Height = new GridLength(28);
                WorkspaceBorder.Margin = new Thickness(4, 0, 4, 4);
                if (_directoryWasVisible)
                {
                    BbsDirectoryAnchorable.Show();
                }

                WindowState = _restoreWindowState;
                _isFullScreen = false;
            }

            ExitFullScreenButton.Visibility = _isFullScreen ? Visibility.Visible : Visibility.Collapsed;
            FullScreenMenuItem.Header = _isFullScreen ? "Exit _Full Screen" : "_Full Screen";
            ActiveTerminal?.FocusTerminal();
        }

        private void OpenDownloadFolder_OnClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string folder = Settings.ResolveDownloadFolder();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The download folder could not be opened.\n\n{ex.Message}",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Informs the user that a BBS must be selected before an operation can proceed.
        /// </summary>
        private static void ShowNoProfileSelectedMessage(string operation)
        {
            Mosaic.UI.Wpf.Controls.MessageBox.Show(
                $"Select a BBS in the directory to {operation}.",
                "BBS Navigator",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private static void ShowNoActiveSessionMessage()
        {
            Mosaic.UI.Wpf.Controls.MessageBox.Show(
                "Open a BBS session first: double-click a system in the directory.",
                "BBS Navigator",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void ShowScriptEditor_OnClick(object sender, RoutedEventArgs e)
        {
            if (_scriptEditorDocument != null)
            {
                _scriptEditorDocument.IsActive = true;
                return;
            }

            // Configure the environment before docking; the editor's default is created at template application.
            var environment = new ScriptEnvironment();
            RegisterScriptObjects(environment);
            var editor = new ScriptEditorControl { Environment = environment };
            _scriptEditorDocument = DockingManager.Add(editor, "Script Editor", activate: true, canClose: true);
            _scriptEditorDocument.ContentId = "script-editor";
        }

        /// <summary>
        /// Gets the registry of terminal info panels. It outlives every script run and engine, so
        /// panels created by one script can be retrieved by id from any other.
        /// </summary>
        public PanelScriptCommands Panels => _panels ??= new PanelScriptCommands(DockingManager);

        /// <summary>
        /// Exposes the application objects every script environment shares: <c>win</c> and <c>panels</c>.
        /// </summary>
        /// <param name="environment">The environment to register into.</param>
        public void RegisterScriptObjects(ScriptEnvironment environment)
        {
            ArgumentNullException.ThrowIfNull(environment);
            environment.RegisterObject("win", this);
            environment.RegisterObject("panels", Panels);
        }

        private void Options_OnClick(object sender, RoutedEventArgs e)
        {
            ShowOptions();
        }

        /// <summary>
        /// Shows and activates the docked settings. Also used by <c>app:options</c> links in the
        /// user guide.
        /// </summary>
        public void ShowOptions()
        {
            if (SettingsAnchorable.IsHidden)
            {
                SettingsAnchorable.Show();
            }

            if (SettingsAnchorable.IsAutoHidden)
            {
                SettingsAnchorable.ToggleAutoHide();
            }

            SettingsAnchorable.IsSelected = true;
            SettingsAnchorable.IsActive = true;
        }

        /// <summary>
        /// Opens the add-BBS dialog. Also used by <c>app:add-bbs</c> links in the user guide.
        /// </summary>
        public void ShowAddBbs()
        {
            AddBbs_OnClick(this, new RoutedEventArgs());
        }

        private void UserGuide_OnClick(object sender, RoutedEventArgs e)
        {
            if (_userGuideDocument != null)
            {
                _userGuideDocument.IsActive = true;
                return;
            }

            var view = new UserGuideView();
            _userGuideDocument = DockingManager.Add(view, "User Guide", activate: true, canClose: true);
            _userGuideDocument.ContentId = "user-guide";
        }

        private void About_OnClick(object sender, RoutedEventArgs e)
        {
            var about = new AboutWindow
            {
                Owner = this
            };

            about.ShowDialog();
        }

        private void SaveSettings_OnClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current is not App app)
            {
                return;
            }

            try
            {
                app.SaveAppSettingsNow();
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    "Settings saved.",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The settings could not be saved.\n\n{ex.Message}",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void BackupSettings_OnClick(object sender, RoutedEventArgs e)
        {
            if (Application.Current is not App app)
            {
                return;
            }

            try
            {
                string backupFile = app.BackupAppSettings();
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"Settings backed up to:\n\n{backupFile}",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The settings backup could not be created.\n\n{ex.Message}",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void OpenSettingsFolder_OnClick(object sender, RoutedEventArgs e)
        {
            try
            {
                string folder = AppServices.GetRequiredService<JsonFileService>().FolderPath;
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The settings folder could not be opened.\n\n{ex.Message}",
                    "BBS Navigator",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void Exit_OnClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void DockingManager_OnDocumentClosed(object? sender, DocumentClosedEventArgs e)
        {
            if (e.Document.Content is ScriptEditorControl editor)
            {
                editor.Stop();
                if (ReferenceEquals(e.Document, _scriptEditorDocument))
                {
                    _scriptEditorDocument = null;
                }
                else if (editor.SaveObject is BbsProfile profile)
                {
                    _onConnectedEventDocuments.Remove(profile.Id);
                }
                return;
            }

            if (e.Document is LayoutMarkdownEditor { SaveObject: BbsProfile notesProfile })
            {
                _notesDocuments.Remove(notesProfile.Id);
                return;
            }

            if (e.Document.Content is UserGuideView)
            {
                _userGuideDocument = null;
                return;
            }

            if (e.Document.Content is BigListView)
            {
                _bigListDocument = null;
                return;
            }

            if (e.Document.Content is not BbsTerminalView terminal)
            {
                return;
            }

            _documents.Remove(GetDocumentKey(terminal.Profile, terminal.Transport));
            await terminal.DisposeAsync();
        }

        /// <inheritdoc />
        protected override async void OnClosing(CancelEventArgs e)
        {
            if (_shutdownComplete)
            {
                base.OnClosing(e);
                return;
            }

            e.Cancel = true;
            base.OnClosing(e);

            if (_shutdownStarted)
            {
                return;
            }

            foreach (var composer in _composers.Values.ToArray())
            {
                composer.Close();
                if (composer.IsVisible) return;
            }

            _shutdownStarted = true;

            foreach (LayoutDocument document in _documents.Values.ToArray())
            {
                if (document.Content is BbsTerminalView terminal)
                {
                    await terminal.DisposeAsync();
                }
            }

            _documents.Clear();
            _shutdownComplete = true;
            _ = Dispatcher.BeginInvoke(Close);
        }

        /// <inheritdoc />
        protected override void OnClosed(EventArgs e)
        {
            _credentialEncryptionPassphrase = null;
            ThemeManager.ThemeChanged -= ThemeManager_OnThemeChanged;
            base.OnClosed(e);
        }
    }
}
