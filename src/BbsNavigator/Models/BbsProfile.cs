/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;
using Cysharp.Text;
using Mosaic.UI.Wpf.Collections;

namespace BbsNavigator.Models
{
    /// <summary>
    /// Defines a saved bulletin board system endpoint.
    /// </summary>
    public partial class BbsProfile : ObservableObject
    {
        /// <summary>
        /// Gets or sets whether the terminal displays a separate command entry box.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Show Command Box")]
        [ObservableProperty]
        private bool _showCommandBox;

        /// <summary>
        /// Gets or sets the unique profile identifier.
        /// </summary>
        /// <value>The identifier used to associate the profile with an open session.</value>
        [ObservableProperty]
        private Guid _id = Guid.NewGuid();

        /// <summary>
        /// Gets or sets the BBS display name.
        /// </summary>
        /// <value>The name shown in the BBS directory.</value>
        [property: Category("BBS")]
        [ObservableProperty]
        private string _name = "New BBS";

        /// <summary>
        /// Gets or sets the BBS host name or IP address.
        /// </summary>
        /// <value>The network host used to establish the Telnet connection.</value>
        [property: Category("Connection")]
        [ObservableProperty]
        private string _host = "localhost";

        /// <summary>
        /// Gets or sets the BBS Telnet port.
        /// </summary>
        /// <value>The network port used to establish the Telnet connection, or zero when the BBS does not offer Telnet.</value>
        [property: Category("Connection")]
        [property: DisplayName("Telnet port")]
        [property: Description("The port the BBS listens on for Telnet connections. Zero indicates the BBS does not offer Telnet.")]
        [ObservableProperty]
        private int _port = 23;

        /// <summary>
        /// Gets or sets the BBS SSH port.
        /// </summary>
        /// <value>The network port used to establish an SSH connection, or zero when the BBS does not offer SSH.</value>
        [property: Category("Connection")]
        [property: DisplayName("SSH port")]
        [property: Description("The port the BBS listens on for SSH connections. Zero indicates the BBS does not offer SSH.")]
        [ObservableProperty]
        private int _sshPort;

        /// <summary>
        /// Gets or sets the path to the private key file used to authenticate SSH sessions.
        /// </summary>
        /// <value>
        /// The full path of an OpenSSH or PEM private key, or an empty string when SSH sessions
        /// authenticate with a password.
        /// </value>
        [property: Category("Connection")]
        [property: DisplayName("SSH certificate")]
        [property: Description("Optional private key file used to authenticate SSH sessions. Leave blank to authenticate with a password.")]
        [ObservableProperty]
        private string _sshKeyFile = string.Empty;

        /// <summary>
        /// Gets or sets the date and time of the most recent successful connection.
        /// </summary>
        /// <value>The local connection time, or <see langword="null"/> when the profile has not connected.</value>
        [property: Category("Connection")]
        [ObservableProperty]
        private DateTime? _lastConnected;

        /// <summary>
        /// Gets or sets the number of successful connections made to this BBS.
        /// </summary>
        /// <value>The number of successful connections.</value>
        [property: Category("Connection")]
        [property: DisplayName("Successful Connections")]
        [ObservableProperty]
        private int _connectionCount;

        /// <summary>
        /// Gets or sets the BBS description.
        /// </summary>
        /// <value>The descriptive text shown in the BBS directory.</value>
        [property: Category("BBS")]
        [ObservableProperty]
        private string _description = string.Empty;

        /// <summary>
        /// Gets or sets a value that indicates whether this BBS is a favorite.
        /// </summary>
        /// <value><see langword="true"/> when the BBS is a favorite; otherwise, <see langword="false"/>.</value>
        [property: Category("BBS")]
        [property: DisplayName("Favorite")]
        [ObservableProperty]
        private bool _favorite;

        /// <summary>
        /// Gets or sets a value that indicates whether the session reconnects automatically.
        /// </summary>
        /// <value><see langword="true"/> to reconnect after an unexpected disconnect; otherwise, <see langword="false"/>.</value>
        [property: Category("Connection")]
        [property: DisplayName("Reconnect automatically")]
        [ObservableProperty]
        private bool _autoReconnect = true;

        /// <summary>
        /// Gets or sets a value that indicates whether typed characters are echoed locally.
        /// </summary>
        /// <value>True forces local echo on, false forces it off, and null follows Telnet ECHO negotiation.</value>
        [property: Category("Terminal")]
        [property: DisplayName("Show typed characters locally")]
        [property: Browsable(false)]
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LocalEchoMode))]
        private bool? _localEcho;

        /// <summary>
        /// Gets or sets the local echo policy. Automatic follows Telnet ECHO negotiation
        /// and leaves local echo disabled for SSH sessions.
        /// </summary>
        [JsonIgnore]
        [Category("Terminal")]
        [DisplayName("Show typed characters locally")]
        public BbsLocalEchoMode LocalEchoMode
        {
            get => LocalEcho switch
            {
                true => BbsLocalEchoMode.On,
                false => BbsLocalEchoMode.Off,
                null => BbsLocalEchoMode.Automatic
            };
            set => LocalEcho = value switch
            {
                BbsLocalEchoMode.On => true,
                BbsLocalEchoMode.Off => false,
                _ => null
            };
        }

        /// <summary>
        /// Gets or sets a value that indicates whether Backspace sends the DEL character.
        /// </summary>
        /// <value><see langword="true"/> to send DEL; otherwise, <see langword="false"/> to send BS.</value>
        [property: Category("Terminal")]
        [property: DisplayName("Send DEL for Backspace")]
        [property: Description("Sends DEL (0x7F) instead of Ctrl-H/BS (0x08) for systems that require it.")]
        [ObservableProperty]
        private bool _backspaceSendsDelete;

        /// <summary>
        /// Gets or sets the encoding used to interpret terminal text.
        /// </summary>
        /// <value>One of the enumeration values that specifies the terminal encoding.</value>
        [property: Category("Terminal")]
        [property: DisplayName("Text encoding")]
        [property: Description("How incoming bytes are interpreted. CP437 renders classic DOS box-drawing and ANSI art correctly.")]
        [ObservableProperty]
        private BbsEncoding _terminalEncoding = BbsEncoding.Cp437;

        /// <summary>
        /// Gets or sets the terminal emulation used for this BBS.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Terminal emulation")]
        [property: Description("How escape sequences and special keys are interpreted.")]
        [ObservableProperty]
        private BbsTerminalEmulation _terminalEmulation = BbsTerminalEmulation.AnsiBbs;

        /// <summary>
        /// Gets or sets the terminal grid mode used for this BBS.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Display mode")]
        [property: Description("Classic mode uses an IBM VGA font on a fixed 80 by 25 grid; responsive mode follows the window size.")]
        [ObservableProperty]
        private BbsTerminalDisplayMode _terminalDisplayMode = BbsTerminalDisplayMode.Responsive;

        /// <summary>
        /// Gets or sets whether classic display mode uses the bundled CP437 font.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Use CP437 font")]
        [property: Description("Use the bundled IBM VGA-style font in classic 80 by 25 mode. When disabled, the terminal font selected in Options is used.")]
        [ObservableProperty]
        private bool _useCp437Font;

        /// <summary>
        /// Gets or sets an optional Telnet TTYPE override. A blank value uses the default
        /// associated with <see cref="TerminalEmulation"/>.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Telnet terminal type")]
        [property: Description("Optional terminal name reported to the BBS. Leave blank to use the emulation's normal value.")]
        [ObservableProperty]
        private string _terminalType = string.Empty;

        /// <summary>
        /// Gets or sets whether DoorWay extended-key mode starts enabled.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Start in DoorWay mode")]
        [property: Description("Sends DOS scan codes for Alt, function, and navigation keys used by some BBS doors.")]
        [ObservableProperty]
        private bool _doorwayMode;

        /// <summary>
        /// Gets or sets whether the numeric keypad starts as navigation keys, as if Num Lock were off.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Start with keypad as arrows")]
        [property: Description("The numeric keypad sends arrow, Home, End, Page Up/Down, Insert, and Delete keys regardless of Num Lock, for games that move with the keypad.")]
        [ObservableProperty]
        private bool _numericKeypadNavigation;

        /// <summary>
        /// Gets or sets whether sessions with this BBS are captured to a log file.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Capture sessions")]
        [property: Description("Records received text, with escape sequences removed, to a log in the download folder's Logs subfolder.")]
        [ObservableProperty]
        private bool _captureSession;

        /// <summary>
        /// Gets or sets whether the saved login macro runs after a Telnet connection opens.
        /// </summary>
        [property: Category("Login")]
        [property: DisplayName("Log in automatically")]
        [ObservableProperty]
        private bool _autoLogin;

        /// <summary>
        /// Gets or sets the script run after each successful connection, with the associated terminal exposed as <c>term</c>.
        /// </summary>
        [property: Browsable(false)]
        [ObservableProperty]
        private string? _onConnectedEvent;

        /// <summary>
        /// Gets or sets whether aliases entered in this board's command box are processed.
        /// </summary>
        [property: Category("Terminal")]
        [property: DisplayName("Enable aliases")]
        [property: Description("When disabled, alias names are sent to the BBS as typed instead of running their scripts.")]
        [ObservableProperty]
        private bool _aliasesEnabled = true;

        /// <summary>
        /// Gets or sets free-form markdown notes about this BBS.
        /// </summary>
        [property: Browsable(false)]
        [ObservableProperty]
        private string? _notes;

        /// <summary>
        /// Gets or sets the tokenized login text sent by automatic and manual login.
        /// </summary>
        [property: Category("Login")]
        [property: DisplayName("Login macro")]
        [property: Description("Text sent for login. Use {USERNAME}, {PASSWORD}, and {ENTER}; the password itself remains encrypted.")]
        [ObservableProperty]
        private string _loginMacro = "{USERNAME}{ENTER}{PASSWORD}{ENTER}";

        /// <summary>
        /// Gets or sets whether login uses explicit prompt-aware steps instead of the legacy macro.
        /// </summary>
        [ObservableProperty]
        private bool _useLoginSequence;

        /// <summary>
        /// Gets or sets the ordered login actions. Credentials are resolved only at execution time.
        /// </summary>
        public List<LoginStep> LoginSteps { get; set; } = new();

        /// <summary>
        /// Gets or sets the aliases that run scripts when entered in this board's command box.
        /// </summary>
        public ConcurrentObservableCollection<Alias> Aliases { get; set; } = new();

        /// <summary>
        /// Gets or sets the triggers for complete received lines. Mutate this collection on the UI dispatcher.
        /// </summary>
        public System.Collections.ObjectModel.ObservableCollection<Trigger> Triggers { get; set; } = new();

        /// <summary>
        /// Gets or sets a value that indicates whether received lines can start trigger scripts.
        /// </summary>
        [ObservableProperty]
        private bool _triggersEnabled = true;

        /// <summary>
        /// Gets or sets the per-board character delay, or -1 to use the application setting.
        /// </summary>
        public int PasteCharacterDelayOverride { get; set; } = -1;

        /// <summary>
        /// Gets or sets the additional delay after each pasted line, in milliseconds.
        /// </summary>
        public int PasteLineDelayMilliseconds { get; set; } = 100;

        /// <summary>
        /// Gets or sets the current connection state.
        /// </summary>
        /// <value>One of the enumeration values that describes the BBS session state.</value>
        [JsonIgnore]
        [ObservableProperty]
        private BbsConnectionState _connectionState = BbsConnectionState.Disconnected;

        /// <summary>
        /// Gets or sets the protected credential envelope associated with the profile.
        /// </summary>
        /// <value>The encrypted credentials, or <see langword="null"/> when none are stored.</value>
        [property: Browsable(false)]
        [ObservableProperty]
        private string? _encryptedCredentials;

        /// <summary>
        /// Gets a value that indicates whether this profile contains an encrypted credential record.
        /// </summary>
        [JsonIgnore]
        public bool HasCredentials => !string.IsNullOrWhiteSpace(EncryptedCredentials);

        /// <summary>
        /// Gets the host and port in display form.
        /// </summary>
        [JsonIgnore]
        public string Endpoint => $"{Host}:{Port}";

        /// <summary>
        /// Gets the host and SSH port in display form.
        /// </summary>
        [JsonIgnore]
        public string SshEndpoint => $"{Host}:{SshPort}";

        /// <summary>
        /// Gets a value that indicates whether the profile has an endpoint to connect to over Telnet.
        /// </summary>
        [JsonIgnore]
        public bool CanConnectTelnet => !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535;

        /// <summary>
        /// Gets a value that indicates whether the profile has an endpoint to connect to over SSH.
        /// </summary>
        [JsonIgnore]
        public bool CanConnectSsh => !string.IsNullOrWhiteSpace(Host) && SshPort is > 0 and <= 65535;

        /// <summary>
        /// Gets a value that indicates whether the profile offers both Telnet and SSH.
        /// </summary>
        [JsonIgnore]
        public bool CanConnectTelnetAndSsh => CanConnectTelnet && CanConnectSsh;

        /// <summary>
        /// Gets a value that indicates whether SSH sessions authenticate with a private key file.
        /// </summary>
        [JsonIgnore]
        public bool HasSshKeyFile => !string.IsNullOrWhiteSpace(SshKeyFile);

        /// <summary>
        /// Gets the port shown in the BBS directory. A board that offers only SSH shows its SSH port.
        /// </summary>
        [JsonIgnore]
        public int DirectoryPort => CanConnectTelnet || !CanConnectSsh ? Port : SshPort;

        partial void OnHostChanged(string value)
        {
            OnPropertyChanged(nameof(Endpoint));
            OnPropertyChanged(nameof(SshEndpoint));
            OnPropertyChanged(nameof(CanConnectTelnet));
            OnPropertyChanged(nameof(CanConnectSsh));
            OnPropertyChanged(nameof(CanConnectTelnetAndSsh));
            OnPropertyChanged(nameof(DirectoryPort));
        }

        partial void OnPortChanged(int value)
        {
            OnPropertyChanged(nameof(Endpoint));
            OnPropertyChanged(nameof(CanConnectTelnet));
            OnPropertyChanged(nameof(CanConnectTelnetAndSsh));
            OnPropertyChanged(nameof(DirectoryPort));
        }

        partial void OnSshPortChanged(int value)
        {
            OnPropertyChanged(nameof(SshEndpoint));
            OnPropertyChanged(nameof(CanConnectSsh));
            OnPropertyChanged(nameof(CanConnectTelnetAndSsh));
            OnPropertyChanged(nameof(DirectoryPort));
        }

        partial void OnSshKeyFileChanged(string value)
        {
            OnPropertyChanged(nameof(HasSshKeyFile));
        }

        partial void OnEncryptedCredentialsChanged(string? value)
        {
            OnPropertyChanged(nameof(HasCredentials));
        }

        /// <summary>
        /// Overridden ToString() returns a key used in searching on the UI.
        /// </summary>
        public override string ToString()
        {
            using (var sb = ZString.CreateStringBuilder())
            {
                sb.Append($"{Name},{Host}:{Port},{Description}");
                return sb.ToString();
            }
        }
    }
}
