/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using BbsNavigator.Common;
using BbsNavigator.Models;
using BbsNavigator.Networking;
using BbsNavigator.Transfers;
using Microsoft.Win32;
using Mosaic.UI.Wpf.Controls.VT52Terminal;
using Mosaic.UI.Wpf.Themes;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BbsNavigator.Views
{
    /// <summary>
    /// Hosts a VT terminal and owns the lifetime of one BBS connection, including file
    /// transfers, session capture, and live connection statistics.
    /// </summary>
    public partial class BbsTerminalView : UserControl, IAsyncDisposable
    {
        /// <summary>
        /// Matches ANSI/VT escape sequences so captured session logs contain readable text.
        /// </summary>
        private static readonly Regex _escapeSequences = new(
            @"\x1B(\[[0-9;?]*[@-~]|\][^\x07\x1B]*(\x07|\x1B\\)?|[@-Z\\-_])",
            RegexOptions.Compiled);

        private static readonly Regex _loginTokens = new(
            @"\{(USERNAME|PASSWORD|ENTER)\}",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// How many raw session bytes are retained so the screen can be redrawn under a new
        /// text encoding without reconnecting.
        /// </summary>
        private const int RawLogCapacity = 256 * 1024;

        private readonly AppSettings _settings;
        private readonly IBbsConnection _connection;
        private readonly string _endpoint;
        private readonly Func<Task<BbsCredentials?>>? _credentialProvider;
        private readonly CancellationTokenSource _lifetimeCancellation = new();
        private readonly CancellationToken _lifetimeToken;
        private readonly SemaphoreSlim _connectionGate = new(1, 1);
        private readonly object _disposeLock = new();
        private readonly object _captureLock = new();
        private readonly DispatcherTimer _statsTimer;
        private readonly RawTerminalLog _rawLog = new(RawLogCapacity);
        private readonly Stopwatch _transferStopwatch = new();
        private Task? _disposeTask;
        private volatile bool _disposed;
        private bool _manualDisconnect;
        private int _reconnectScheduled;
        private int _reconnectAttemptCount;
        private bool _autoReconnectCanceled;
        private CancellationTokenSource? _reconnectCancellation;
        private CancellationTokenSource? _connectionCancellation;
        private int _scrollToEndQueued;
        private volatile bool _transferActive;
        private CancellationTokenSource? _transferCts;
        private DispatcherTimer? _transferUiTimer;
        private StreamWriter? _captureWriter;
        private string _zmodemDetectTail = string.Empty;
        private BbsCredentials? _credentials;
        private bool _scrollbackLocked;

        /// <summary>
        /// Initializes a terminal document for the specified profile.
        /// </summary>
        /// <param name="profile">The saved BBS profile to connect to.</param>
        /// <param name="settings">The application settings that supply terminal and transfer options.</param>
        /// <param name="transport">The protocol the session runs over. Telnet is the default for a BBS.</param>
        /// <param name="credentials">Credentials already resolved for this session.</param>
        /// <param name="credentialProvider">Obtains saved credentials when a Telnet login action needs them.</param>
        /// <exception cref="ArgumentException">An SSH session was requested without credentials.</exception>
        public BbsTerminalView(
            BbsProfile profile,
            AppSettings settings,
            BbsTransport transport = BbsTransport.Telnet,
            BbsCredentials? credentials = null,
            Func<Task<BbsCredentials?>>? credentialProvider = null)
        {
            InitializeComponent();
            _lifetimeToken = _lifetimeCancellation.Token;
            Profile = profile;
            _settings = settings;
            Transport = transport;
            _credentials = credentials;
            _credentialProvider = credentialProvider;

            if (transport == BbsTransport.Ssh)
            {
                if (credentials == null)
                {
                    throw new ArgumentException("An SSH session requires a username and password.", nameof(credentials));
                }

                if (string.IsNullOrEmpty(credentials.Password) && string.IsNullOrWhiteSpace(credentials.KeyFile))
                {
                    throw new ArgumentException("An SSH session requires a password or a private key file.", nameof(credentials));
                }

                _endpoint = $"{profile.SshEndpoint} (SSH)";
                _connection = new BbsSshConnection(
                    profile.Host,
                    profile.SshPort,
                    credentials.UserName,
                    credentials.Password,
                    credentials.KeyFile,
                    credentials.KeyPassphrase)
                {
                    Encoding = profile.TerminalEncoding.ToEncoding()
                };
            }
            else
            {
                _endpoint = profile.Endpoint;
                _connection = new BbsTelnetConnection(profile.Host, profile.Port)
                {
                    Encoding = profile.TerminalEncoding.ToEncoding(),
                    KeepAliveInterval = TimeSpan.FromSeconds(Math.Max(0, settings.KeepAliveSeconds)),
                    TerminalType = string.IsNullOrWhiteSpace(profile.TerminalType)
                        ? profile.TerminalEmulation.ToTerminalType()
                        : profile.TerminalType.Trim()
                };
            }

            Terminal.EmulationMode = profile.TerminalEmulation.ToTerminalMode();
            Terminal.DoorwayMode = profile.DoorwayMode;
            Terminal.PasteCharacterDelay = settings.PastePacingMilliseconds;
            Terminal.MaxScrollbackLines = settings.MaxScrollbackLines;
            Terminal.AutoResizeTerminal = profile.TerminalDisplayMode == BbsTerminalDisplayMode.Responsive;
            if (!Terminal.AutoResizeTerminal)
            {
                if (profile.UseCp437Font)
                {
                    Terminal.FontFamily = new System.Windows.Media.FontFamily(
                        new Uri("pack://application:,,,/BbsNavigator;component/"),
                        "./Assets/#PxPlus IBM VGA8");
                    Terminal.FontWeight = FontWeights.Normal;
                }

                Terminal.Resize(25, 80);
            }

            _connection.ConnectionLost += Connection_OnConnectionLost;
            if (_connection is BbsTelnetConnection telnet)
            {
                telnet.RemoteEchoChanged += Connection_OnRemoteEchoChanged;
            }

            UpdateLocalEcho();
            Terminal.Connection = _connection;
            _connection.DataReceived += Connection_OnDataReceived;
            _connection.RawDataReceived += Connection_OnRawDataReceived;
            CommandManager.AddPreviewExecutedHandler(Terminal, TerminalCommand_OnPreviewExecuted);
            profile.PropertyChanged += Profile_OnPropertyChanged;
            Terminal.FontSize = settings.FontSize;
            settings.PropertyChanged += Settings_OnPropertyChanged;
            // The encoding items must exist before the profile becomes the DataContext, or the
            // two-way SelectedItem binding would have nothing to resolve the saved value against.
            EncodingComboBox.ItemsSource = Enum.GetValues<BbsEncoding>();
            DataContext = profile;
            Loaded += BbsTerminalView_OnLoaded;
            Terminal.PreviewMouseWheel += Terminal_OnPreviewMouseWheel;
            Terminal.PreviewMouseLeftButtonUp += Terminal_OnPreviewMouseLeftButtonUp;
            Terminal.PreviewMouseLeftButtonUp += Terminal_OnMouseLeftButtonUpRedirect;
            Terminal.GotKeyboardFocus += Terminal_OnGotKeyboardFocus;
            Terminal.TextArea.SelectionChanged += TerminalSelection_OnChanged;

            ProtocolComboBox.ItemsSource = Enum.GetValues<TransferProtocol>();
            ProtocolComboBox.SelectedItem = settings.DefaultTransferProtocol;
            DoorwayToggle.IsChecked = profile.DoorwayMode;
            KeypadToggle.IsChecked = profile.NumericKeypadNavigation;

            _statsTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _statsTimer.Tick += StatsTimer_OnTick;
            _statsTimer.Start();

            UpdateStatus(BbsConnectionState.Disconnected, $"Ready to connect to {_endpoint}");
        }

        /// <summary>
        /// Gets the saved profile represented by this document.
        /// </summary>
        public BbsProfile Profile { get; }

        /// <summary>
        /// Occurs when the session's BBS details should be opened for editing.
        /// </summary>
        public event EventHandler? EditDetailsRequested;

        private void Options_OnClick(object sender, RoutedEventArgs e)
        {
            EditDetailsRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Occurs when the session's aliases should be opened for editing.
        /// </summary>
        public event RoutedEventHandler? EditAliasesRequested;

        /// <summary>
        /// Occurs when the session's triggers should be opened for editing.
        /// </summary>
        public event RoutedEventHandler? EditTriggersRequested;

        /// <summary>
        /// Occurs when the session's connection event should be opened for editing.
        /// </summary>
        public event RoutedEventHandler? EditOnConnectedEventRequested;

        /// <summary>
        /// Occurs when the session's notes should be opened for editing.
        /// </summary>
        public event RoutedEventHandler? EditNotesRequested;

        private void Edit_OnClick(object sender, RoutedEventArgs e)
        {
            if (sender is Mosaic.UI.Wpf.Controls.SplitButton button)
            {
                button.IsDropDownOpen = true;
            }
        }

        private void EditAliases_OnClick(object sender, RoutedEventArgs e)
        {
            EditAliasesRequested?.Invoke(this, e);
        }

        private void EditTriggers_OnClick(object sender, RoutedEventArgs e)
        {
            EditTriggersRequested?.Invoke(this, e);
        }

        private void EditOnConnectedEvent_OnClick(object sender, RoutedEventArgs e)
        {
            EditOnConnectedEventRequested?.Invoke(this, e);
        }

        private void EditNotes_OnClick(object sender, RoutedEventArgs e)
        {
            EditNotesRequested?.Invoke(this, e);
        }

        /// <summary>
        /// Gets the protocol this session runs over.
        /// </summary>
        public BbsTransport Transport { get; }

        /// <summary>
        /// Gets the application settings that supply the terminal font options bound in XAML.
        /// </summary>
        /// <remarks>
        /// The view's <see cref="FrameworkElement.DataContext"/> is the <see cref="Profile"/>, so the
        /// terminal binds its font through this property with a <c>RelativeSource</c> to the view.
        /// </remarks>
        public AppSettings Settings => _settings;

        /// <summary>
        /// Moves keyboard focus to the command box when enabled, or otherwise to the terminal.
        /// </summary>
        public void FocusTerminal()
        {
            if (Profile.ShowCommandBox && SessionCommandBox.IsEnabled)
            {
                SessionCommandBox.Focus();
                Keyboard.Focus(SessionCommandBox.TextArea);
                return;
            }

            Terminal.Focus();
            Keyboard.Focus(Terminal);
        }

        /// <summary>
        /// Gets whether incoming output is prevented from jumping to the live bottom.
        /// </summary>
        public bool IsScrollbackLocked => _scrollbackLocked;

        /// <summary>
        /// Gets whether DoorWay extended-key mode is active.
        /// </summary>
        public bool IsDoorwayMode => Terminal.DoorwayMode;

        /// <summary>
        /// Toggles DOS DoorWay extended-key mode for the active session.
        /// </summary>
        public void ToggleDoorwayMode()
        {
            DoorwayToggle.IsChecked = DoorwayToggle.IsChecked != true;
        }

        /// <summary>
        /// Toggles whether the numeric keypad sends navigation keys for the active session.
        /// </summary>
        public void ToggleKeypadNavigation()
        {
            KeypadToggle.IsChecked = KeypadToggle.IsChecked != true;
        }

        /// <summary>
        /// Toggles whether the current scrollback position is held as new output arrives.
        /// </summary>
        public void ToggleScrollbackLock()
        {
            ScrollLockToggle.IsChecked = ScrollLockToggle.IsChecked != true;
        }

        /// <summary>
        /// Opens incremental search across the current screen and retained scrollback.
        /// </summary>
        public void SearchTerminal()
        {
            _scrollbackLocked = true;
            ScrollLockToggle.IsChecked = true;
            Terminal.OpenSearch();
        }

        /// <summary>
        /// Sends the profile's saved username without exposing it on the application UI.
        /// </summary>
        public async Task SendUserNameAsync()
        {
            await RunTextOperationAsync(async ct =>
            {
                BbsCredentials? credentials = await GetCredentialsAsync();
                ct.ThrowIfCancellationRequested();
                if (credentials == null) throw new InvalidOperationException("No saved credentials are available.");
                await SendPacedAsync(credentials.UserName, CharacterDelay, 0, false, ct);
            }, "Saved username sent.");
        }

        /// <summary>
        /// Sends the profile's saved password without placing it on the clipboard.
        /// </summary>
        public async Task SendPasswordAsync()
        {
            await RunTextOperationAsync(async ct =>
            {
                BbsCredentials? credentials = await GetCredentialsAsync();
                ct.ThrowIfCancellationRequested();
                if (credentials == null) throw new InvalidOperationException("No saved credentials are available.");
                await SendPacedAsync(credentials.Password, CharacterDelay, 0, false, ct);
            }, "Saved password sent.");
        }

        /// <summary>
        /// Runs the selected login sequence or legacy macro using saved credentials.
        /// </summary>
        public Task SendLoginAsync() => RunLoginAsync(automatic: false);

        private async Task<BbsCredentials?> GetCredentialsAsync()
        {
            if (_credentials != null)
            {
                return _credentials;
            }

            if (_credentialProvider == null)
            {
                return null;
            }

            _credentials = await _credentialProvider();
            return _credentials;
        }

        /// <summary>
        /// Gets whether a file transfer is currently running.
        /// </summary>
        public bool IsTransferActive => _transferActive;

        /// <summary>
        /// Gets the transfer protocol selected in this session's status bar.
        /// </summary>
        private TransferProtocol SelectedProtocol =>
            ProtocolComboBox.SelectedItem is TransferProtocol protocol ? protocol : _settings.DefaultTransferProtocol;

        #region Connection lifecycle

        /// <summary>
        /// Attempts to establish the BBS connection.
        /// </summary>
        /// <param name="reconnecting">Whether this is an automatic reconnection attempt.</param>
        public async Task ConnectAsync(bool reconnecting = false)
        {
            if (_disposed)
            {
                return;
            }

            bool gateEntered = false;
            try
            {
                await _connectionGate.WaitAsync(_lifetimeToken);
                gateEntered = true;

                if (_disposed || _connection.IsConnected)
                {
                    return;
                }

                _manualDisconnect = false;
                Interlocked.Increment(ref _triggerGeneration);
                _triggerLines.Reset();

                // A session dropped mid-screen can leave a scroll region, origin mode, or a partial
                // escape sequence behind that would trap the new session's output on the last line.
                // Resetting before connecting guarantees nothing from the new session is written first.
                if (reconnecting && _settings.ClearScreenOnReconnect)
                {
                    Terminal.Reset(Terminal.Rows, Terminal.Columns);
                    _rawLog.Clear();
                }

                UpdateStatus(
                    reconnecting ? BbsConnectionState.Reconnecting : BbsConnectionState.Connecting,
                    reconnecting ? $"Reconnecting to {_endpoint}…" : $"Connecting to {_endpoint}…");

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken);
                Interlocked.Exchange(ref _connectionCancellation, timeoutCts)?.Dispose();
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_settings.ConnectTimeoutSeconds, 1, 300)));

                await StopSendingAsync();
                _connectionEpoch++;
                _loginPrompts.Reset();
                await _connection.ConnectAsync(timeoutCts.Token);
                _reconnectAttemptCount = 0;
                UpdateStatus(BbsConnectionState.Connected, $"Connected to {_endpoint}");
                Profile.LastConnected = DateTime.Now;
                Profile.ConnectionCount++;

                await RunOnConnectedEventAsync();
                if (_disposed || _manualDisconnect || !_connection.IsConnected)
                {
                    return;
                }

                if (Transport == BbsTransport.Telnet && Profile.AutoLogin)
                {
                    await RunLoginAsync(automatic: true);
                }

                FocusTerminal();
            }
            catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested)
            {
            }
            catch (OperationCanceledException) when (_manualDisconnect || _autoReconnectCanceled)
            {
            }
            catch (OperationCanceledException)
            {
                UpdateStatus(BbsConnectionState.Faulted, $"The connection attempt to {_endpoint} timed out.");
                ScheduleReconnect();
            }
            catch (ObjectDisposedException) when (_disposed)
            {
            }
            catch (Exception ex)
            {
                UpdateStatus(BbsConnectionState.Faulted, DescribeConnectError(ex));
                ScheduleReconnect();
            }
            finally
            {
                Interlocked.Exchange(ref _connectionCancellation, null);

                if (gateEntered)
                {
                    _connectionGate.Release();
                }
            }
        }

        /// <summary>
        /// Produces a friendly description for a failed connection attempt.
        /// </summary>
        private string DescribeConnectError(Exception ex)
        {
            return ex switch
            {
                System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.HostNotFound } =>
                    $"The host name '{Profile.Host}' could not be resolved.",
                System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused } =>
                    $"{_endpoint} refused the connection.",
                System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.TimedOut } =>
                    $"The connection attempt to {_endpoint} timed out.",
                Renci.SshNet.Common.SshAuthenticationException =>
                    $"{Profile.Host} rejected the SSH login. Check the credentials saved for this BBS.",
                Renci.SshNet.Common.SshConnectionException =>
                    $"The SSH session with {_endpoint} could not be established: {ex.Message}",
                _ => ex.Message
            };
        }

        private async void BbsTerminalView_OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= BbsTerminalView_OnLoaded;

            if (FindResource("ViewFadeIn") is Storyboard fadeIn)
            {
                BeginStoryboard(fadeIn);
            }

            // Started here rather than in the constructor so a file error can be reported over a
            // visible window.
            CaptureToggle.IsChecked = Profile.CaptureSession;

            UpdateStatus(BbsConnectionState.Connecting, $"Connecting to {_endpoint}…");
            await Dispatcher.Yield(DispatcherPriority.Background);
            await ConnectAsync();
        }

        private void Connection_OnConnectionLost(object? sender, Exception? exception)
        {
            Dispatcher.BeginInvoke(() =>
            {
                StopSending();
                StopAliasScripts();
                if (_disposed || _manualDisconnect)
                {
                    return;
                }

                UpdateStatus(
                    BbsConnectionState.Faulted,
                    exception?.Message ?? "The remote system closed the connection.");
                ScheduleReconnect();
            });
        }

        private void Connection_OnDataReceived(object? sender, string data)
        {
            if (_disposed)
            {
                return;
            }

            WriteCapture(data);
            _loginPrompts.Append(data);
            RaiseTextReceived(data);
            int triggerGeneration = Volatile.Read(ref _triggerGeneration);
            Dispatcher.BeginInvoke(() =>
            {
                if (triggerGeneration == _triggerGeneration)
                {
                    ProcessTriggerText(data);
                }
            });
            DetectZmodemStart(data);

            if (Interlocked.Exchange(ref _scrollToEndQueued, 1) != 0)
            {
                return;
            }

            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    if (!_disposed && !_scrollbackLocked)
                    {
                        Terminal.ScrollToEnd();
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _scrollToEndQueued, 0);
                }
            }, DispatcherPriority.Render);
        }

        private void Connection_OnRawDataReceived(ReadOnlySpan<byte> payload)
        {
            if (_disposed)
            {
                return;
            }

            _rawLog.Append(payload);
        }

        private async void TerminalCommand_OnPreviewExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            if (e.Command == VT52Terminal.PasteTextCommand || e.Command == ApplicationCommands.Paste)
            {
                e.Handled = true;
                try
                {
                    string text = Clipboard.GetText();
                    await SendPreparedTextAsync(text, _settings.PreviewMultilinePaste && (text.Contains('\n') || text.Contains('\r')));
                }
                catch (Exception ex) { ShowTransientStatus($"Could not paste: {ex.Message}"); }
                return;
            }
            // Clearing the screen also drops the bytes behind it, so a later encoding change does
            // not resurrect content the user just cleared.
            if (e.Command == VT52Terminal.ClearTerminalCommand)
            {
                _rawLog.Clear();
            }
        }

        private void Connection_OnRemoteEchoChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(UpdateLocalEcho));
        }

        private void UpdateLocalEcho()
        {
            if (!_disposed)
            {
                Terminal.LocalEcho = Profile.LocalEcho
                    ?? (_connection is BbsTelnetConnection telnet && !telnet.RemoteEchoEnabled);
            }
        }

        private void Settings_OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            if (e.PropertyName == nameof(AppSettings.FontSize))
            {
                double size = Math.Clamp(_settings.FontSize, 8, 32);
                if (Terminal.FontSize != size)
                {
                    Terminal.FontSize = size;
                }
            }
        }

        private void Profile_OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            if (e.PropertyName == nameof(BbsProfile.LocalEcho))
            {
                UpdateLocalEcho();
            }
            else if (e.PropertyName == nameof(BbsProfile.TerminalEncoding))
            {
                ApplyTerminalEncoding();
            }
            else if (e.PropertyName == nameof(BbsProfile.CaptureSession))
            {
                CaptureToggle.IsChecked = Profile.CaptureSession;
            }
        }

        /// <summary>
        /// Applies the profile's encoding to the live connection and redraws the screen by
        /// replaying the retained session bytes through the new decoder.
        /// </summary>
        private void ApplyTerminalEncoding()
        {
            var encoding = Profile.TerminalEncoding.ToEncoding();
            _connection.Encoding = encoding;

            byte[] raw = _rawLog.Snapshot();
            Terminal.Reset(Terminal.Rows, Terminal.Columns);

            if (raw.Length > 0)
            {
                // The oldest retained bytes may start mid-sequence once the log has wrapped; the
                // emulator simply discards whatever it cannot parse.
                Terminal.Add(encoding.GetString(raw));
            }

            Terminal.ScrollToEnd();
            ShowTransientStatus($"Text encoding changed to {DescribeEncoding(Profile.TerminalEncoding)}.");
        }

        /// <summary>
        /// Returns the short status-bar name for an encoding.
        /// </summary>
        private static string DescribeEncoding(BbsEncoding encoding)
        {
            return encoding switch
            {
                BbsEncoding.Cp437 => "CP437",
                BbsEncoding.Latin1 => "Latin-1",
                _ => "UTF-8"
            };
        }

        /// <summary>
        /// Queues an automatic reconnection attempt when the profile allows it and the session has
        /// not already exhausted <see cref="AppSettings.ReconnectAttempts"/>.
        /// </summary>
        private void ScheduleReconnect()
        {
            if (!Profile.AutoReconnect || _manualDisconnect || _autoReconnectCanceled || _disposed)
            {
                return;
            }

            int maxAttempts = Math.Max(0, _settings.ReconnectAttempts);

            if (maxAttempts == 0)
            {
                return;
            }

            if (_reconnectAttemptCount >= maxAttempts)
            {
                UpdateStatus(
                    BbsConnectionState.Faulted,
                    $"Could not reconnect to {_endpoint} after {maxAttempts} {(maxAttempts == 1 ? "attempt" : "attempts")}. Click Reconnect to try again.");
                return;
            }

            if (Interlocked.Exchange(ref _reconnectScheduled, 1) != 0)
            {
                return;
            }

            UpdateReconnectCancelButton();
            _ = ReconnectAfterDelayAsync();
        }

        private async Task ReconnectAfterDelayAsync()
        {
            int delaySeconds = Math.Max(1, _settings.ReconnectDelaySeconds);
            int maxAttempts = Math.Max(0, _settings.ReconnectAttempts);
            int attempt = _reconnectAttemptCount + 1;

            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken);
            Interlocked.Exchange(ref _reconnectCancellation, cancellation)?.Dispose();

            try
            {
                // Tick the delay down a second at a time so the banner shows the user exactly how
                // long is left before the next attempt.
                for (int remaining = delaySeconds; remaining > 0; remaining--)
                {
                    string countdown = $"Reconnecting in {remaining} {(remaining == 1 ? "second" : "seconds")}… (attempt {attempt} of {maxAttempts})";

                    if (remaining == delaySeconds)
                    {
                        UpdateStatus(BbsConnectionState.Reconnecting, countdown);
                    }
                    else
                    {
                        // Only the first tick pulses the banner; the rest just rewrite the text.
                        StatusText.Text = countdown;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token);
                }

                if (_manualDisconnect || _disposed)
                {
                    return;
                }

                _reconnectAttemptCount = attempt;
                await ConnectAsync(reconnecting: true);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                Interlocked.CompareExchange(ref _reconnectCancellation, null, cancellation);
                cancellation.Dispose();
                Interlocked.Exchange(ref _reconnectScheduled, 0);
                UpdateReconnectCancelButton();

                if (!_connection.IsConnected && !_manualDisconnect && !_disposed)
                {
                    ScheduleReconnect();
                }
            }
        }

        /// <summary>
        /// Cancels the active automatic reconnect cycle, including its pending delay.
        /// </summary>
        private void CancelPendingReconnect()
        {
            try
            {
                Interlocked.Exchange(ref _reconnectCancellation, null)?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            Interlocked.Exchange(ref _reconnectScheduled, 0);
            UpdateReconnectCancelButton();
        }

        private void UpdateReconnectCancelButton()
        {
            CancelReconnectButton.Visibility = Volatile.Read(ref _reconnectScheduled) != 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private async void Reconnect_OnClick(object sender, RoutedEventArgs e)
        {
            // A reconnect the user asked for starts the attempt budget over and re-arms the
            // automatic retries the Cancel button may have turned off.
            CancelPendingReconnect();
            _autoReconnectCanceled = false;
            _reconnectAttemptCount = 0;
            await ConnectAsync(reconnecting: true);
        }

        private async void Disconnect_OnClick(object sender, RoutedEventArgs e)
        {
            await DisconnectAsync();
        }

        /// <summary>
        /// Stops the pending reconnect and suppresses automatic reconnects for the rest of this
        /// session. Clicking Reconnect re-arms them.
        /// </summary>
        private void CancelReconnect_OnClick(object sender, RoutedEventArgs e)
        {
            _autoReconnectCanceled = true;
            CancelPendingReconnect();

            // Abandon an attempt that is already in flight as well; ConnectAsync swallows the
            // cancellation while _autoReconnectCanceled is set, so this message is the last word.
            try
            {
                Volatile.Read(ref _connectionCancellation)?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            if (_connection.IsConnected)
            {
                // The attempt beat the click; keep the session and just stop future retries.
                ShowTransientStatus("Automatic reconnect disabled for this session.");
                return;
            }

            UpdateStatus(
                BbsConnectionState.Disconnected,
                $"Automatic reconnect to {_endpoint} canceled. Click Reconnect to try again.");
        }

        /// <summary>
        /// Closes the connection at the user's request, canceling any active transfer.
        /// </summary>
        private async Task DisconnectAsync(string? statusMessage = null)
        {
            if (_disposed)
            {
                return;
            }

            _transferCts?.Cancel();

            // Stop reconnecting before waiting on the gate: an in-flight attempt can hold it for the
            // full connect timeout, and the waiting delay would otherwise fire once it is released.
            _manualDisconnect = true;
            CancelPendingReconnect();
            StopAliasScripts();
            await StopSendingAsync();
            try
            {
                Volatile.Read(ref _connectionCancellation)?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            bool gateEntered = false;
            try
            {
                await _connectionGate.WaitAsync(_lifetimeToken);
                gateEntered = true;

                if (_disposed)
                {
                    return;
                }

                _manualDisconnect = true;
                _reconnectAttemptCount = 0;
                await _connection.DisconnectAsync();

                if (!_disposed)
                {
                    UpdateStatus(
                        BbsConnectionState.Disconnected,
                        statusMessage ?? $"Disconnected from {_endpoint}");
                }
            }
            catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested)
            {
            }
            catch (ObjectDisposedException) when (_disposed)
            {
            }
            finally
            {
                if (gateEntered)
                {
                    _connectionGate.Release();
                }
            }
        }

        private void UpdateStatus(BbsConnectionState state, string message)
        {
            Profile.ConnectionState = state;
            StatusText.Text = message;
            StatusBadge.Text = state.ToString();
            BusyRing.IsActive = state is BbsConnectionState.Connecting or BbsConnectionState.Reconnecting;
            ReconnectButton.IsEnabled = state is not BbsConnectionState.Connecting and not BbsConnectionState.Reconnecting;
            DisconnectButton.IsEnabled = state == BbsConnectionState.Connected;
            StatusBadge.Background = FindResource(state switch
            {
                BbsConnectionState.Connected => MosaicTheme.SuccessBrush,
                BbsConnectionState.Faulted => MosaicTheme.ErrorBrush,
                BbsConnectionState.Connecting or BbsConnectionState.Reconnecting => MosaicTheme.WarningBrush,
                _ => MosaicTheme.ControlBorderBrush
            }) as System.Windows.Media.Brush;

            UpdateTransferButtons();

            if (FindResource("StatusPulse") is Storyboard pulse)
            {
                BeginStoryboard(pulse);
            }
        }

        /// <summary>
        /// Shows an informational message in the banner without changing the connection state.
        /// </summary>
        private void ShowTransientStatus(string message)
        {
            StatusText.Text = message;

            if (FindResource("StatusPulse") is Storyboard pulse)
            {
                BeginStoryboard(pulse);
            }
        }

        private void UpdateTransferButtons()
        {
            bool enabled = _connection.IsConnected && !_transferActive && _textCancellation == null;
            UploadButton.IsEnabled = enabled;
            DownloadButton.IsEnabled = enabled;
            SessionCommandBox.IsEnabled = enabled;
            ProtocolComboBox.IsEnabled = !_transferActive;
        }

        #endregion

        #region Statistics and zoom

        private void StatsTimer_OnTick(object? sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            TrafficText.Text = $"↓ {FormatBytes(_connection.BytesReceived)}   ↑ {FormatBytes(_connection.BytesSent)}";

            DateTime? connectedAt = _connection.ConnectedAtUtc;
            DurationText.Text = connectedAt.HasValue
                ? (DateTime.UtcNow - connectedAt.Value).ToString(@"hh\:mm\:ss")
                : "--:--:--";
        }

        /// <summary>
        /// Formats a byte count using the most readable unit.
        /// </summary>
        private static string FormatBytes(long bytes)
        {
            return bytes switch
            {
                < 1024 => $"{bytes} B",
                < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
                < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
                _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB"
            };
        }

        private void Terminal_OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            {
                if (e.Delta > 0)
                {
                    ScrollLockToggle.IsChecked = true;
                }

                return;
            }

            double newSize = Math.Clamp(Terminal.FontSize + (e.Delta > 0 ? 1 : -1), 8, 32);
            Terminal.FontSize = newSize;
            _settings.FontSize = newSize;
            e.Handled = true;
        }

        private void TerminalSelection_OnChanged(object? sender, EventArgs e)
        {
            if (Mouse.LeftButton == MouseButtonState.Released)
            {
                CopyTerminalSelectionToClipboard();
            }
        }

        private void Terminal_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            CopyTerminalSelectionToClipboard();
        }

        private void CopyTerminalSelectionToClipboard()
        {
            if (!_settings.CopySelectedTextToClipboard)
            {
                return;
            }

            string selectedText = Terminal.TextArea.Selection.GetText();
            if (string.IsNullOrEmpty(selectedText))
            {
                return;
            }

            try
            {
                Clipboard.SetText(selectedText);
            }
            catch (COMException)
            {
                // Another process can temporarily hold the clipboard open.
            }
        }

        private void DoorwayToggle_OnChecked(object sender, RoutedEventArgs e)
        {
            Terminal.DoorwayMode = true;
            Profile.DoorwayMode = true;
            DoorwayText.Text = "DoorWay On";
            ShowTransientStatus("DoorWay mode is on; DOS extended keys are sent to the BBS.");
        }

        private void DoorwayToggle_OnUnchecked(object sender, RoutedEventArgs e)
        {
            Terminal.DoorwayMode = false;
            Profile.DoorwayMode = false;
            DoorwayText.Text = "DoorWay Off";
        }

        private void KeypadToggle_OnChecked(object sender, RoutedEventArgs e)
        {
            Terminal.NumericKeypadNavigation = true;
            Profile.NumericKeypadNavigation = true;
            KeypadText.Text = "Keypad Arrows";
        }

        private void KeypadToggle_OnUnchecked(object sender, RoutedEventArgs e)
        {
            Terminal.NumericKeypadNavigation = false;
            Profile.NumericKeypadNavigation = false;
            KeypadText.Text = "Keypad Numbers";
        }

        private void ScrollLockToggle_OnChecked(object sender, RoutedEventArgs e)
        {
            _scrollbackLocked = true;
            ScrollLockText.Text = "Scroll Locked";
        }

        private void ScrollLockToggle_OnUnchecked(object sender, RoutedEventArgs e)
        {
            _scrollbackLocked = false;
            ScrollLockText.Text = "Live Output";
            Terminal.ScrollToEnd();
        }

        #endregion

        #region Session capture

        private void CaptureToggle_OnChecked(object sender, RoutedEventArgs e)
        {
            try
            {
                string logFolder = Path.Combine(_settings.ResolveDownloadFolder(), "Logs");
                Directory.CreateDirectory(logFolder);
                string safeName = string.Join("_", Profile.Name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
                // Telnet and SSH sessions for one profile share the setting, so they can start in the
                // same second and must not collide on a file name.
                string transportSuffix = Transport == BbsTransport.Ssh ? " (SSH)" : string.Empty;
                string path = Path.Combine(logFolder, $"{safeName}{transportSuffix} {DateTime.Now:yyyy-MM-dd HHmmss}.log");

                lock (_captureLock)
                {
                    _captureWriter?.Dispose();
                    _captureWriter = new StreamWriter(path, append: false) { AutoFlush = true };
                }

                Profile.CaptureSession = true;
                CaptureDot.Foreground = FindResource(MosaicTheme.ErrorBrush) as System.Windows.Media.Brush;
                CaptureDot.Opacity = 1.0;
                ShowTransientStatus($"Capturing session to {path}");
            }
            catch (Exception ex)
            {
                CaptureToggle.IsChecked = false;
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    $"The capture file could not be created.\n\n{ex.Message}",
                    "Session Capture",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void CaptureToggle_OnUnchecked(object sender, RoutedEventArgs e)
        {
            StopCapture();
            Profile.CaptureSession = false;
            CaptureDot.ClearValue(TextBlock.ForegroundProperty);
            CaptureDot.Opacity = 0.6;
            ShowTransientStatus("Session capture stopped.");
        }

        /// <summary>
        /// Toggles session capture; used by the main window menu.
        /// </summary>
        public void ToggleCapture()
        {
            CaptureToggle.IsChecked = CaptureToggle.IsChecked != true;
        }

        private void StopCapture()
        {
            lock (_captureLock)
            {
                _captureWriter?.Dispose();
                _captureWriter = null;
            }
        }

        /// <summary>
        /// Appends received text to the capture log with escape sequences removed. Runs on
        /// the socket thread.
        /// </summary>
        private void WriteCapture(string data)
        {
            if (_captureWriter == null)
            {
                return;
            }

            try
            {
                string text = _escapeSequences.Replace(data, string.Empty).Replace("\r", string.Empty);

                lock (_captureLock)
                {
                    _captureWriter?.Write(text);
                }
            }
            catch (Exception)
            {
                // Disk trouble must never take down the session; stop capturing instead.
                StopCapture();
                Dispatcher.BeginInvoke(() => CaptureToggle.IsChecked = false);
            }
        }

        #endregion

        #region File transfers

        /// <summary>
        /// Watches the incoming text stream for a ZMODEM start signature so downloads can
        /// begin automatically and uploads can be suggested. Runs on the socket thread.
        /// </summary>
        private void DetectZmodemStart(string data)
        {
            if (_transferActive)
            {
                return;
            }

            string combined = _zmodemDetectTail + data;
            _zmodemDetectTail = combined.Length > 6 ? combined[^6..] : combined;

            // "*\x18B00" announces ZRQINIT (the remote is about to send files);
            // "*\x18B01" announces ZRINIT (the remote is waiting to receive files).
            if (combined.Contains("B00", StringComparison.Ordinal))
            {
                _zmodemDetectTail = string.Empty;

                if (_settings.AutoStartZmodemDownloads)
                {
                    Dispatcher.BeginInvoke(async () =>
                    {
                        if (!_transferActive && !_disposed)
                        {
                            ShowTransientStatus("ZMODEM download detected — receiving…");
                            await RunTransferAsync(TransferDirection.Download, TransferProtocol.Zmodem, interactive: false);
                        }
                    });
                }
                else
                {
                    Dispatcher.BeginInvoke(() => ShowTransientStatus("The remote system started a ZMODEM send. Click Download to receive."));
                }
            }
            else if (combined.Contains("B01", StringComparison.Ordinal))
            {
                _zmodemDetectTail = string.Empty;
                Dispatcher.BeginInvoke(() => ShowTransientStatus("The remote system is ready to receive — click Upload to send files."));
            }
        }

        private async void Download_OnClick(object sender, RoutedEventArgs e)
        {
            await RunTransferAsync(TransferDirection.Download, SelectedProtocol, interactive: true);
        }

        private async void Upload_OnClick(object sender, RoutedEventArgs e)
        {
            await RunTransferAsync(TransferDirection.Upload, SelectedProtocol, interactive: true);
        }

        /// <summary>
        /// Starts a download with the currently selected protocol; used by the main window menu.
        /// </summary>
        public Task StartDownloadAsync() => RunTransferAsync(TransferDirection.Download, SelectedProtocol, interactive: true);

        /// <summary>
        /// Starts an upload with the currently selected protocol; used by the main window menu.
        /// </summary>
        public Task StartUploadAsync() => RunTransferAsync(TransferDirection.Upload, SelectedProtocol, interactive: true);

        private void TransferCancel_OnClick(object sender, RoutedEventArgs e)
        {
            _transferCts?.Cancel();
            TransferCancelButton.IsEnabled = false;
            TransferTitle.Text = "Canceling…";
        }

        /// <summary>
        /// Runs one upload or download session end to end: prompts for files, takes over
        /// the byte stream, drives the protocol engine, and restores the terminal.
        /// </summary>
        /// <param name="direction">Whether files are being sent or received.</param>
        /// <param name="protocol">The protocol to use.</param>
        /// <param name="interactive">Whether the transfer was requested by the user (shows pickers and result dialogs).</param>
        private async Task RunTransferAsync(TransferDirection direction, TransferProtocol protocol, bool interactive)
        {
            if (_transferActive || _disposed || !_connection.IsConnected)
            {
                return;
            }

            // Gather everything that needs user input before touching the connection.
            List<string>? uploadFiles = null;
            string downloadFolder = _settings.ResolveDownloadFolder();
            string xmodemFileName = "download.bin";

            if (direction == TransferDirection.Upload)
            {
                var dialog = new OpenFileDialog
                {
                    Title = "Choose files to upload",
                    Multiselect = protocol is TransferProtocol.Zmodem or TransferProtocol.Ymodem,
                    CheckFileExists = true
                };

                if (dialog.ShowDialog(Window.GetWindow(this)) != true)
                {
                    return;
                }

                uploadFiles = dialog.FileNames.ToList();
            }
            else if (protocol is TransferProtocol.Xmodem or TransferProtocol.XmodemCrc or TransferProtocol.Xmodem1K)
            {
                // XMODEM does not transmit a file name, so ask where to save.
                var dialog = new SaveFileDialog
                {
                    Title = "Save downloaded file as",
                    InitialDirectory = downloadFolder,
                    FileName = "download.bin"
                };

                if (dialog.ShowDialog(Window.GetWindow(this)) != true)
                {
                    return;
                }

                downloadFolder = Path.GetDirectoryName(dialog.FileName) ?? downloadFolder;
                xmodemFileName = Path.GetFileName(dialog.FileName);
            }

            _transferActive = true;
            await StopSendingAsync();
            if (_disposed || !_connection.IsConnected) { _transferActive = false; return; }
            _transferCts = new CancellationTokenSource();
            Terminal.SendKeyboardInputToConnection = false;
            UpdateTransferButtons();
            ShowTransferPanel(direction, protocol);

            var progressSink = new LatestProgressSink();
            _transferStopwatch.Restart();

            _transferUiTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(150)
            };
            _transferUiTimer.Tick += (_, _) => RenderTransferProgress(progressSink);
            _transferUiTimer.Start();

            string resultMessage;
            bool succeeded = false;

            try
            {
                using IBbsBinaryChannel channel = _connection.EnterBinaryMode();
                CancellationToken token = _transferCts.Token;

                TransferResult result = await Task.Run(() => direction == TransferDirection.Download
                    ? protocol == TransferProtocol.Zmodem
                        ? new ZmodemReceiver().ReceiveAsync(channel, downloadFolder, progressSink, token,
                            $"{Profile.Id:N}:{Transport}:{_endpoint}", ChooseDownloadResumeAsync)
                        : new XymodemReceiver(protocol).ReceiveAsync(channel, downloadFolder, xmodemFileName, progressSink, token)
                    : protocol == TransferProtocol.Zmodem
                        ? new ZmodemSender().SendAsync(channel, uploadFiles!, progressSink, token)
                        : new XymodemSender(protocol).SendAsync(channel, uploadFiles!, progressSink, token));

                succeeded = true;
                string verb = direction == TransferDirection.Download ? "Received" : "Sent";
                string fileSummary = result.Files.Count == 1
                    ? $"'{result.Files[0]}'"
                    : $"{result.Files.Count} files";
                resultMessage = $"{verb} {fileSummary} ({FormatBytes(result.TotalBytes)}) in {result.Elapsed.TotalSeconds:0.#}s.";
            }
            catch (OperationCanceledException)
            {
                resultMessage = "The transfer was canceled.";
            }
            catch (TransferException ex)
            {
                resultMessage = $"The transfer failed: {ex.Message}";
            }
            catch (InvalidOperationException ex)
            {
                resultMessage = $"The transfer could not start: {ex.Message}";
            }
            catch (IOException ex)
            {
                resultMessage = $"A file error interrupted the transfer: {ex.Message}";
            }
            catch (Exception ex)
            {
                resultMessage = $"An unexpected error interrupted the transfer: {ex.Message}";
            }
            finally
            {
                _transferUiTimer?.Stop();
                _transferUiTimer = null;
                _transferCts?.Dispose();
                _transferCts = null;
                _transferActive = false;

                if (!_disposed)
                {
                    Terminal.SendKeyboardInputToConnection = true;
                    HideTransferPanel();
                    UpdateTransferButtons();
                    FocusTerminal();
                }
            }

            if (_disposed)
            {
                return;
            }

            ShowTransientStatus(resultMessage);

            if (interactive && !succeeded)
            {
                Mosaic.UI.Wpf.Controls.MessageBox.Show(
                    resultMessage,
                    "File Transfer",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Renders the most recent progress snapshot into the transfer card.
        /// </summary>
        private void RenderTransferProgress(LatestProgressSink sink)
        {
            if (!sink.TryRead(out TransferSnapshot snapshot))
            {
                return;
            }

            TransferTitle.Text = string.IsNullOrEmpty(snapshot.FileName)
                ? snapshot.Message
                : $"{snapshot.Message} {snapshot.FileName}  (file {snapshot.FileIndex})";

            if (snapshot.FileSize > 0)
            {
                TransferProgressBar.IsIndeterminate = false;
                TransferProgressBar.Value = Math.Min(100, snapshot.BytesTransferred * 100.0 / snapshot.FileSize);
                TransferDetailText.Text = $"{FormatBytes(snapshot.BytesTransferred)} of {FormatBytes(snapshot.FileSize)}";
            }
            else
            {
                TransferProgressBar.IsIndeterminate = snapshot.BytesTransferred == 0;
                TransferProgressBar.Value = 0;
                TransferDetailText.Text = FormatBytes(snapshot.BytesTransferred);
            }

            double seconds = _transferStopwatch.Elapsed.TotalSeconds;
            if (seconds > 0.5 && snapshot.BytesTransferred > 0)
            {
                double cps = snapshot.BytesTransferred / seconds;
                string eta = snapshot.FileSize > 0 && cps > 1
                    ? $" — {TimeSpan.FromSeconds((snapshot.FileSize - snapshot.BytesTransferred) / cps):mm\\:ss} left"
                    : string.Empty;
                TransferStatsText.Text = $"{FormatBytes((long)cps)}/s{eta}";
            }
        }

        private void ShowTransferPanel(TransferDirection direction, TransferProtocol protocol)
        {
            TransferTitle.Text = direction == TransferDirection.Download
                ? "Waiting for the remote system to send…"
                : "Waiting for the remote system to receive…";
            TransferDetailText.Text = protocol.ToString().ToUpperInvariant();
            TransferStatsText.Text = string.Empty;
            TransferProgressBar.Value = 0;
            TransferProgressBar.IsIndeterminate = true;
            TransferCancelButton.IsEnabled = true;
            TransferPanel.Visibility = Visibility.Visible;

            if (FindResource("TransferPanelShow") is Storyboard show)
            {
                BeginStoryboard(show);
            }
        }

        private void HideTransferPanel()
        {
            if (FindResource("TransferPanelHide") is Storyboard hide)
            {
                BeginStoryboard(hide);
            }
            else
            {
                TransferPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void TransferPanelHide_OnCompleted(object? sender, EventArgs e)
        {
            if (!_transferActive)
            {
                TransferPanel.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// A lock-free progress sink that keeps only the most recent snapshot; the UI
        /// renders it on a timer so high-rate protocol progress cannot flood the dispatcher.
        /// </summary>
        private sealed class LatestProgressSink : IProgress<TransferSnapshot>
        {
            private readonly object _gate = new();
            private TransferSnapshot _snapshot;
            private bool _hasValue;

            /// <inheritdoc />
            public void Report(TransferSnapshot value)
            {
                lock (_gate)
                {
                    _snapshot = value;
                    _hasValue = true;
                }
            }

            /// <summary>
            /// Reads the latest snapshot if one has arrived since the last read.
            /// </summary>
            public bool TryRead(out TransferSnapshot snapshot)
            {
                lock (_gate)
                {
                    snapshot = _snapshot;
                    bool had = _hasValue;
                    _hasValue = false;
                    return had;
                }
            }
        }

        #endregion

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            lock (_disposeLock)
            {
                return new ValueTask(_disposeTask ??= DisposeCoreAsync());
            }
        }

        private async Task DisposeCoreAsync()
        {
            _disposed = true;
            _manualDisconnect = true;
            _transferCts?.Cancel();
            _lifetimeCancellation.Cancel();
            await StopSendingAsync();
            _statsTimer.Stop();
            _transferUiTimer?.Stop();
            StopCapture();
            _connection.ConnectionLost -= Connection_OnConnectionLost;
            _connection.DataReceived -= Connection_OnDataReceived;
            _connection.RawDataReceived -= Connection_OnRawDataReceived;
            if (_connection is BbsTelnetConnection telnet)
            {
                telnet.RemoteEchoChanged -= Connection_OnRemoteEchoChanged;
            }

            Profile.PropertyChanged -= Profile_OnPropertyChanged;
            _settings.PropertyChanged -= Settings_OnPropertyChanged;
            CommandManager.RemovePreviewExecutedHandler(Terminal, TerminalCommand_OnPreviewExecuted);
            Terminal.PreviewMouseLeftButtonUp -= Terminal_OnPreviewMouseLeftButtonUp;
            Terminal.PreviewMouseLeftButtonUp -= Terminal_OnMouseLeftButtonUpRedirect;
            Terminal.GotKeyboardFocus -= Terminal_OnGotKeyboardFocus;
            Terminal.TextArea.SelectionChanged -= TerminalSelection_OnChanged;
            Terminal.Connection = null;

            await _connectionGate.WaitAsync();
            try
            {
                await _connection.DisposeAsync();
            }
            finally
            {
                _connectionGate.Release();
                _connectionGate.Dispose();
                _lifetimeCancellation.Dispose();
                Profile.ConnectionState = BbsConnectionState.Disconnected;
            }
        }
    }
}
