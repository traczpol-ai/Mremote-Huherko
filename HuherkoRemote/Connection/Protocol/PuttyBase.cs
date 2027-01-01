using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.Cmdline;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI;
using HuherkoRemote.UI.Tabs;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// ReSharper disable ArrangeAccessorOwnerBody

namespace HuherkoRemote.Connection.Protocol
{
    [SupportedOSPlatform("windows")]
    public class PuttyBase : ProtocolBase, ISupportsLogOff
    {
        private const int IDM_RECONF = 0x50; // PuTTY Settings Menu ID
        private bool _isPuttyNg;
        private TerminalTitleOnTab _terminalTitle;
        private readonly DisplayProperties _display = new();
        private Panel? _puttyContainerPanel; // Panel to hold PuTTY with margins
        // Hands the private key from a password vault to PuTTY, as long as the session lasts
        private PuttyKeyPipe? _keyPipe;
        // Read from 1Password by ReadExternalCredentialsAsync, and used once by Connect
        private ExternalConnectors.OP.OnePasswordRead _onePasswordRead;
        // Cancelled when the connection ends, so that the one-time password is not offered any longer
        private CancellationTokenSource? _sshOtpCancellation;

        #region Public Properties

        protected Putty_Protocol PuttyProtocol { private get; set; }

        protected Putty_SSHVersion PuttySSHVersion { private get; set; }

        public IntPtr PuttyHandle { get; set; }

        /// <summary>
        /// The session only carries another connection, whose tab it is in.
        /// </summary>
        internal bool IsSshTunnel { get; set; }

        private Process? PuttyProcess { get; set; }

        public static string? PuttyPath { get; set; }

        public bool Focused => NativeMethods.GetForegroundWindow() == PuttyHandle;

        /// <summary>
        /// SSH, Telnet and rlogin end in a login shell, which "exit" logs off. Raw and serial
        /// connections have no shell of their own to end, so they don't offer log off.
        /// </summary>
        public bool CanLogOff => PuttyHandle != IntPtr.Zero && PuttyProtocol is Putty_Protocol.ssh or Putty_Protocol.telnet or Putty_Protocol.rlogin;

        /// <summary>
        /// Logs off by typing "exit" and Enter into the shell, the same way the opening command
        /// is typed after connecting. When the shell ends, PuTTY closes the connection and the tab.
        /// "exit" reaches whatever runs in the foreground: inside a nested shell (sudo -s, su) it
        /// only leaves that shell, and inside an editor it would be typed as text.
        /// </summary>
        public Task LogOffAsync()
        {
            if (!CanLogOff)
                return Task.CompletedTask;

            NativeMethods.SetForegroundWindow(PuttyHandle);
            SendKeys.SendWait("exit\n");
            return Task.CompletedTask;
        }

        #endregion

        #region Private Events & Handlers

        private void ProcessExited(object sender, EventArgs e)
        {
            StopServingSshOtp();
            StopServingPrivateKey();
            CleanupEmbeddedPutty();
            Event_Closed(this);
        }

        private void CleanupEmbeddedPutty()
        {
            if (InterfaceControl != null)
            {
                try
                {
                    InterfaceControl.Resize -= InterfaceControl_Resize;
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                        Language.PuttyStuff + ": Error removing resize handler: " + ex.Message, true);
                }
            }

            try
            {
                _puttyContainerPanel?.Dispose();
                _puttyContainerPanel = null;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    Language.PuttyStuff + ": Error disposing container panel: " + ex.Message, true);
            }

            if (PuttyHandle != IntPtr.Zero)
            {
                try
                {
                    NativeMethods.SetParent(PuttyHandle, IntPtr.Zero);
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                        Language.PuttyStuff + ": Error detaching PuTTY from parent: " + ex.Message, true);
                }

                PuttyHandle = IntPtr.Zero;
            }
        }

        internal static void AddArgumentString(CommandLineArguments arguments, string rawArguments)
        {
            if (string.IsNullOrWhiteSpace(rawArguments))
                return;

            foreach (Match match in Regex.Matches(rawArguments, @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|\S+"))
            {
                string token = match.Value.Trim();
                if (token.Length == 0)
                    continue;

                if (token.StartsWith('"') && token.EndsWith('"') || token.StartsWith('\'') && token.EndsWith('\''))
                {
                    token = token[1..^1];
                }

                arguments.Add(token);
            }
        }

        private void StopServingPrivateKey() => Interlocked.Exchange(ref _keyPipe, null)?.Dispose();

        /// <summary>
        /// Makes a private key from a password vault ready for PuTTY. A key that PuTTY could not use is left out with a
        /// warning, and the connection goes on with the password.
        /// </summary>
        private void ServePrivateKey(ExternalConnectors.VaultPrivateKey? key)
        {
            StopServingPrivateKey();
            if (key == null) return;
            try
            {
                _keyPipe = new PuttyKeyPipe(key.ToPuttyFile());
            }
            catch (ExternalConnectors.VaultPrivateKeyException ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.VaultKeyUnusable + Environment.NewLine + Describe(ex.Problem));
            }
        }

        private static string Describe(ExternalConnectors.PrivateKeyProblem problem) => problem switch
        {
            ExternalConnectors.PrivateKeyProblem.Passphrase => Language.VaultKeyPassphrase,
            ExternalConnectors.PrivateKeyProblem.Unsupported => Language.VaultKeyUnsupported,
            ExternalConnectors.PrivateKeyProblem.TooShort => Language.VaultKeyTooShort,
            _ => Language.VaultKeyUnreadable
        };

        private bool TryGetPuTTYBorderSizes(out int leftBorder, out int topBorder, out int rightBorder, out int bottomBorder)
        {
            leftBorder = 8;
            topBorder = 30;
            rightBorder = 8;
            bottomBorder = 8;

            if (PuttyHandle == IntPtr.Zero)
                return false;

            if (!NativeMethods.GetWindowRect(PuttyHandle, out NativeMethods.RECT windowRect) ||
                !NativeMethods.GetClientRect(PuttyHandle, out NativeMethods.RECT internalClientRect))
            {
                return false;
            }

            long windowWidth = windowRect.right - windowRect.left;
            long windowHeight = windowRect.bottom - windowRect.top;
            long clientWidth = internalClientRect.right - internalClientRect.left;
            long clientHeight = internalClientRect.bottom - internalClientRect.top;

            int calcLeftBorder = (int)internalClientRect.left;
            int calcTopBorder = (int)internalClientRect.top;
            int calcRightBorder = (int)(windowWidth - clientWidth - calcLeftBorder);
            int calcBottomBorder = (int)(windowHeight - clientHeight - calcTopBorder);

            if (calcLeftBorder > 0 && calcLeftBorder < 50 &&
                calcTopBorder > 0 && calcTopBorder < 100 &&
                calcRightBorder > 0 && calcRightBorder < 50 &&
                calcBottomBorder > 0 && calcBottomBorder < 50)
            {
                leftBorder = calcLeftBorder;
                topBorder = calcTopBorder;
                rightBorder = calcRightBorder;
                bottomBorder = calcBottomBorder;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Removes ALL window decorations from the embedded PuTTY window.
        /// Called initially when embedding and then on every resize to ensure styles persist.
        /// Uses DWM to remove the frame completely.
        /// </summary>
        private void RemovePuttyWindowDecorations()
        {
            if (PuttyHandle == IntPtr.Zero)
                return;

            try
            {
                // Remove ALL standard window styles
                int style = NativeMethods.GetWindowLong(PuttyHandle, NativeMethods.GWL_STYLE);
                style &= ~(NativeMethods.WS_CAPTION |         // Title bar
                           NativeMethods.WS_THICKFRAME |      // Resizable border
                           NativeMethods.WS_BORDER |          // Static border
                           NativeMethods.WS_VSCROLL |         // Vertical scrollbar
                           NativeMethods.WS_HSCROLL |         // Horizontal scrollbar
                           NativeMethods.WS_MINIMIZEBOX |     // Minimize button
                           NativeMethods.WS_MAXIMIZEBOX |     // Maximize button
                           NativeMethods.WS_SYSMENU);         // System menu
                NativeMethods.SetWindowLong(PuttyHandle, NativeMethods.GWL_STYLE, style);

                // Remove ALL extended window styles
                int exStyle = NativeMethods.GetWindowLong(PuttyHandle, NativeMethods.GWL_EXSTYLE);
                exStyle &= ~(NativeMethods.WS_EX_STATICEDGE |      // Static edge border
                             NativeMethods.WS_EX_CLIENTEDGE |      // Client edge border (3D effect)
                             NativeMethods.WS_EX_WINDOWEDGE);      // Window edge border  
                NativeMethods.SetWindowLong(PuttyHandle, NativeMethods.GWL_EXSTYLE, exStyle);

                // Use DWM (Desktop Window Manager) to extend client area into the frame
                // This removes the frame drawing completely for a seamless look
                try
                {
                    // Extend margins: -1 means extend into entire non-client area
                    NativeMethods.MARGINS margins = new() { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
                    NativeMethods.DwmExtendFrameIntoClientArea(PuttyHandle, ref margins);
                }
                catch
                {
                    // DWM might not be available on all Windows versions; continue anyway
                }

                // Force recalculation of the window frame
                NativeMethods.SetWindowPos(PuttyHandle, IntPtr.Zero,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    $"Error removing PuTTY window decorations: {ex.Message}", true);
            }
        }

        /// <summary>
        /// Handles resize events to reapply border removal styles.
        /// Decorations can re-appear after resize, so we need to continuously remove them.
        /// Uses dynamically calculated border values with fallback to defaults if calculation fails.
        /// </summary>
        private void InterfaceControl_Resize(object sender, EventArgs e)
        {
            if (PuttyHandle == IntPtr.Zero)
                return;

            RemovePuttyWindowDecorations();
            ResizeEmbeddedPutty();
        }

        /// <summary>
        /// Stretches the embedded (non-PuTTYNG) window to fill the container panel,
        /// pushing the window decorations outside the visible panel area.
        /// Shared by the initial embed and all subsequent resize events.
        /// </summary>
        private void ResizeEmbeddedPutty()
        {
            if (PuttyHandle == IntPtr.Zero)
                return;

            // Use the container panel if it exists, otherwise use InterfaceControl
            Rectangle clientRect = _puttyContainerPanel?.ClientRectangle ?? InterfaceControl.ClientRectangle;

            if (clientRect.Width <= 0 || clientRect.Height <= 0)
                return;

            TryGetPuTTYBorderSizes(out int leftBorder, out int topBorder, out int rightBorder, out int bottomBorder);

            // Apply calculated offsets to hide borders outside panel
            NativeMethods.MoveWindow(PuttyHandle,
                clientRect.X - leftBorder,
                clientRect.Y - topBorder,
                clientRect.Width + leftBorder + rightBorder,
                clientRect.Height + topBorder + bottomBorder,
                true);
        }

        #endregion

        #region Public Methods

        public bool isRunning()
        {
            return PuttyProcess?.HasExited == false;
        }

        /// <summary>
        /// Who listens on the local port of the tunnel. Without the process of this session nobody is expected there.
        /// </summary>
        internal LocalPortState GetTunnelPortState(int port)
        {
            Process? process = PuttyProcess;
            try
            {
                return process is { HasExited: false }
                    ? LocalPortListeners.GetState(port, process.Id)
                    : LocalPortState.Free;
            }
            catch (InvalidOperationException)
            {
                // The session was closed in the meantime.
                return LocalPortState.Free;
            }
        }

        // How long PuTTY gets to open the password pipe before we give up, so a PuTTY that
        // never starts does not leave the password waiting in memory forever.
        internal static readonly TimeSpan PasswordPipeTimeout = TimeSpan.FromSeconds(30);

        internal static string CreateSecretPipeName() => $"HuherkoRemoteSecretPipe{Guid.NewGuid():N}";

        internal static async Task ServePasswordAsync(string pipeName, string password, TimeSpan timeout)
        {
            try
            {
                using CancellationTokenSource cts = new(timeout);
                using NamedPipeServerStream server = CreatePipeServer(pipeName);
                await server.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
                using StreamWriter writer = new(server);
                await writer.WriteAsync(password).ConfigureAwait(false);
                await writer.FlushAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.PuttyPasswordPipeTimedOut, true);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.PuttyPasswordPipeFailed, ex, MessageClass.WarningMsg, false);
            }
        }

        /// <summary>
        /// Reads from 1Password the item that <see cref="Connect"/> will ask for, under the same conditions, so
        /// that the UI thread is not blocked while op waits (#3628).
        /// </summary>
        public override async Task ReadExternalCredentialsAsync(ConnectionInfo info)
        {
            if (info is PuttySessionInfo || PuttyProtocol != Putty_Protocol.ssh) return;
            if (info.ExternalCredentialProvider != ExternalCredentialProvider.OnePassword) return;

            _onePasswordRead = await ExternalConnectors.OP.OnePasswordCli.ReadPasswordAsync($"{info.UserViaAPI}");
        }

        public override bool Connect()
        {
            bool started = false;

            try
            {
                _isPuttyNg = PuttyTypeDetector.GetPuttyType() == PuttyTypeDetector.PuttyType.PuttyNg;

                // Validate PuttyPath to prevent command injection
                PathValidator.ValidateExecutablePathOrThrow(PuttyPath, nameof(PuttyPath));

                // Before any credential is read or served: options that act on this computer need consent
                if (!PuttyLocalOptions.Allow(InterfaceControl.Info))
                    return false;

                PuttyProcess = new Process
                {
                    StartInfo =
                    {
                        UseShellExecute = false,
                        FileName = PuttyPath
                    }
                };

                CommandLineArguments arguments = new() { EscapeForShell = false };

                arguments.Add("-load", InterfaceControl.Info.PuttySession);

                if (!(InterfaceControl.Info is PuttySessionInfo))
                {
                    arguments.Add("-" + PuttyProtocol);

                    if (PuttyProtocol == Putty_Protocol.ssh)
                    {

                        string username = InterfaceControl.Info?.Username ?? "";
                        //string password = InterfaceControl.Info?.Password?.ConvertToUnsecureString() ?? "";
                        string password = InterfaceControl.Info?.Password ?? "";
                        string UserViaAPI = InterfaceControl.Info?.UserViaAPI ?? "";
                        ExternalConnectors.VaultPrivateKey? privatekey = null;

                        // access secret server api if necessary
                        if (InterfaceControl.Info?.ExternalCredentialProvider == ExternalCredentialProvider.DelineaSecretServer)
                        {
                            try
                            {
                                ExternalConnectors.DSS.SecretServerInterface.FetchSecretFromServer($"{UserViaAPI}", out username, out password, out _, out privatekey);
                            }
                            catch (Exception ex)
                            {
                                Event_ErrorOccured(this, "Secret Server Interface Error: " + ex.Message, 0);
                            }
                        }
                        else if (InterfaceControl.Info?.ExternalCredentialProvider == ExternalCredentialProvider.ClickstudiosPasswordState)
                        {
                            try
                            {
                                ExternalConnectors.CPS.PasswordstateInterface.FetchSecretFromServer($"{UserViaAPI}", out username, out password, out _, out privatekey);
                            }
                            catch (Exception ex)
                            {
                                Event_ErrorOccured(this, "Passwordstate Interface Error: " + ex.Message, 0);
                            }
                        }
                        else if (InterfaceControl.Info?.ExternalCredentialProvider == ExternalCredentialProvider.OnePassword) {
                            try
                            {
                                string domain = "";
                                ExternalConnectors.OP.OnePasswordRead readAhead = _onePasswordRead;
                                _onePasswordRead = null;
                                ExternalConnectors.OP.OnePasswordCli.ReadPassword(readAhead, $"{UserViaAPI}", ref username, ref password, ref domain, ref privatekey);
                                // An SSH key item has no user name of its own, so the one of the connection counts.
                                if (privatekey != null && string.IsNullOrEmpty(username)) username = InterfaceControl.Info?.Username ?? "";
                            }
                            catch (ExternalConnectors.OP.OnePasswordCliException ex)
                            {
                                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.ECPOnePasswordCommandLine + ": " + ex.Arguments);
                                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.ECPOnePasswordReadFailed + Environment.NewLine + ex.Message);
                            }
                        }
                        else if (InterfaceControl.Info?.ExternalCredentialProvider == ExternalCredentialProvider.VaultOpenbao) {
                            try {
                                if (InterfaceControl.Info?.VaultOpenbaoSecretEngine == VaultOpenbaoSecretEngine.SSHOTP)
                                    ExternalConnectors.VO.VaultOpenbao.ReadOtpSSH($"{InterfaceControl.Info?.VaultOpenbaoMount}", $"{InterfaceControl.Info?.VaultOpenbaoRole}", $"{InterfaceControl.Info?.Username}", $"{InterfaceControl.Info?.Hostname}", out password);
                                else
                                    ExternalConnectors.VO.VaultOpenbao.ReadPasswordSSH((int)InterfaceControl.Info?.VaultOpenbaoSecretEngine, InterfaceControl.Info?.VaultOpenbaoMount ?? "", InterfaceControl.Info?.VaultOpenbaoRole ?? "", InterfaceControl.Info?.Username ?? "root", out password);
                            } catch (ExternalConnectors.VO.VaultOpenbaoException ex) {
                                Event_ErrorOccured(this, "Secret Server Interface Error: " + ex.Message, 0);
                            }
                        }

                        ServePrivateKey(privatekey);

                        if (string.IsNullOrEmpty(username))
                        {
                            switch (Properties.OptionsCredentialsPage.Default.EmptyCredentials)
                            {
                                case "windows":
                                    username = Environment.UserName;
                                    break;
                                case "custom" when !string.IsNullOrEmpty(Properties.OptionsCredentialsPage.Default.DefaultUsername):
                                    username = Properties.OptionsCredentialsPage.Default.DefaultUsername;
                                    break;
                                case "custom":

                                    if (Properties.OptionsCredentialsPage.Default.ExternalCredentialProviderDefault == ExternalCredentialProvider.DelineaSecretServer)
                                    {
                                        try
                                        {
                                            ExternalConnectors.DSS.SecretServerInterface.FetchSecretFromServer(
                                                $"{Properties.OptionsCredentialsPage.Default.UserViaAPIDefault}", out username, out password, out _, out _);
                                        }
                                        catch (Exception ex)
                                        {
                                            Event_ErrorOccured(this, "Secret Server Interface Error: " + ex.Message, 0);
                                        }
                                    }

                                    break;
                            }
                        }


                        if (string.IsNullOrEmpty(password) && _keyPipe != null)
                        {
                            if (Properties.OptionsCredentialsPage.Default.EmptyCredentials == "custom")
                            {
                                password = OptionPasswords.Unprotect(Properties.OptionsCredentialsPage.Default.DefaultPassword);
                            }
                        }

                        arguments.Add("-" + (int)PuttySSHVersion);

                        if (!Force.HasFlag(ConnectionInfo.Force.NoCredentials))
                        {
                            if (!string.IsNullOrEmpty(username))
                            {
                                arguments.Add("-l", username);
                            }

                            if (!string.IsNullOrEmpty(password))
                            {
                                string pipeName = CreateSecretPipeName();
                                // write data to pipe; times out if PuTTY never connects
                                _ = ServePasswordAsync(pipeName, password, PasswordPipeTimeout);
                                // start putty with piped password
                                arguments.Add("-pwfile", $"\\\\.\\PIPE\\{pipeName}");
                                //arguments.Add("-pw", password);
                            }
                        }

                        if (UsesSshOtpAuthPlugin(InterfaceControl.Info)) {
                            if (!_isPuttyNg) {
                                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, "Cannot connect to VaultOpenbao ssh otp without using puttyng to inject authenticator plugin");
                                return false;
                            }
                            string pipename = CreateSecretPipeName();
                            try {
                                AddAuthPluginArguments(arguments, $"{App.Info.GeneralAppInfo.HomePath}\\vault-ssh-helper-plugin.exe", username, pipename, GetSystemAnsiCodePage());
                            } catch (ArgumentException ex) {
                                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, "Cannot connect to VaultOpenbao ssh otp: " + ex.Message);
                                return false;
                            }
                            StopServingSshOtp();
                            _sshOtpCancellation = new CancellationTokenSource();
                            // The pipe exists when this call returns, before PuTTY and its plugin start.
                            _ = ServeSshOtpAsync(pipename, password, username, InterfaceControl.Info.Hostname,
                                                 InterfaceControl.Info.Port, SshOtpPipeTimeout, _sshOtpCancellation.Token);
                        }

                        // PuTTY tries the key first and then the password, if there are both.
                        if (_keyPipe != null)
                        {
                            arguments.Add("-i", _keyPipe.Path);
                        }

                    }

                    arguments.Add("-P", InterfaceControl.Info?.Port.ToString());
                    arguments.Add(InterfaceControl.Info.Hostname);
                }

                if (_isPuttyNg)
                {
                    arguments.Add("-hwndparent", InterfaceControl.Handle.ToString());
                }

                PuttyProcess.StartInfo.Arguments = arguments.ToString();
                // add additional SSH options, f.e. tunnel or noshell parameters that may be specified for the the connnection
                if (!string.IsNullOrEmpty(InterfaceControl.Info.SSHOptions))
                {
                    AddArgumentString(arguments, InterfaceControl.Info.SSHOptions);
                    PuttyProcess.StartInfo.Arguments = arguments.ToString();
                }

                PuttyProcess.EnableRaisingEvents = true;
                PuttyProcess.Exited += ProcessExited;

                // Start the process minimized for non-PuTTYNG so the window
                // does not flash at its default position on screen before
                // being reparented into the Huherko Remote panel.
                if (!_isPuttyNg)
                {
                    PuttyProcess.StartInfo.WindowStyle = ProcessWindowStyle.Minimized;
                }

                PuttyProcess.Start();
                started = true;
                _keyPipe?.AllowReader(PuttyProcess.Id);
                ChildProcessTracker.AddProcess(PuttyProcess);
                PuttyProcess.WaitForInputIdle(Properties.OptionsAdvancedPage.Default.MaxPuttyWaitTime * 1000);

                int startTicks = Environment.TickCount;
                while (PuttyHandle == IntPtr.Zero &&
                        Environment.TickCount < startTicks + Properties.OptionsAdvancedPage.Default.MaxPuttyWaitTime * 1000)
                {
                    if (PuttyProcess.HasExited)
                        break;

                    if (_isPuttyNg)
                    {
                        PuttyHandle = NativeMethods.FindWindowEx(InterfaceControl.Handle, new IntPtr(0), null, null);
                    }
                    else
                    {
                        PuttyProcess.Refresh();
                        IntPtr candidateHandle = PuttyProcess.MainWindowHandle;

                        if (candidateHandle != IntPtr.Zero)
                        {
                            // Check the window class name to distinguish the actual PuTTY
                            // terminal window ("PuTTY") from popup dialogs like the host key
                            // verification alert (class "#32770"). Dialogs must remain as
                            // top-level windows so the user can interact with them.
                            StringBuilder className = new(256);
                            NativeMethods.GetClassName(candidateHandle, className, className.Capacity);
                            string cls = className.ToString();

                            if (cls.Equals("PuTTY", StringComparison.OrdinalIgnoreCase))
                            {
                                PuttyHandle = candidateHandle;
                                // Hide the window immediately so it doesn't flash
                                // at its default position before being reparented.
                                NativeMethods.ShowWindow(PuttyHandle, (int)NativeMethods.SW_HIDE);
                            }
                        }
                    }

                    if (PuttyHandle == IntPtr.Zero)
                    {
                        Thread.Sleep(100);
                    }
                }

                if (!_isPuttyNg)
                {
                    // Create a container panel with 10px margins on all sides
                    _puttyContainerPanel = new Panel
                    {
                        Parent = InterfaceControl,
                        Dock = DockStyle.Fill,
                        Margin = new Padding(10, 10, 10, 10),
                        BackColor = System.Drawing.Color.Black
                    };

                    // Parent PuTTY to the container panel instead of InterfaceControl.
                    // The window is still hidden at this point (SW_HIDE was applied when the
                    // handle was found) so nothing is visible on screen yet.
                    NativeMethods.SetParent(PuttyHandle, _puttyContainerPanel.Handle);

                    // Initial aggressive border and decoration removal
                    RemovePuttyWindowDecorations();

                    // Allow Windows to process the style changes before we size the window.
                    Thread.Sleep(100);
                    RemovePuttyWindowDecorations();

                    // Stretch the still-hidden window to fill the panel BEFORE showing it,
                    // so the user never sees it appear small/centered and then resize.
                    ResizeEmbeddedPutty();

                    // Now that the window already fills the panel, make it visible.
                    NativeMethods.ShowWindow(PuttyHandle, (int)NativeMethods.SW_SHOW);
                    if (NativeMethods.IsIconic(PuttyHandle) != 0)
                    {
                        NativeMethods.ShowWindow(PuttyHandle, (int)NativeMethods.SW_RESTORE);
                    }

                    // CRITICAL: Hook into resize event to reapply decoration removal
                    // This ensures decorations don't reappear when the window is resized
                    InterfaceControl.Resize += InterfaceControl_Resize;

                    Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                        Language.PuttyStuff + ": Border removal hooked to persist through resizes", true);
                }
                else
                {
                    // PuTTYNG attaches itself to the parent panel, but it initially
                    // paints at its saved-session size (smaller than the panel) and is
                    // only stretched later by the Resize() call below. Stretch it to
                    // fill the panel immediately so the user never sees it appear small
                    // and then expand.
                    if (PuttyHandle != IntPtr.Zero && InterfaceControl.Size != Size.Empty)
                    {
                        Rectangle clientRect = InterfaceControl.ClientRectangle;
                        NativeMethods.MoveWindow(PuttyHandle, clientRect.X, clientRect.Y, clientRect.Width, clientRect.Height, true);
                    }
                }

                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.PuttyStuff, true);
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.PuttyHandle, PuttyHandle), true);
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.PuttyTitle, PuttyProcess.MainWindowTitle), true);
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.PanelHandle, InterfaceControl.Parent.Handle), true);

                if (!string.IsNullOrEmpty(InterfaceControl.Info?.OpeningCommand))
                {
                    NativeMethods.SetForegroundWindow(PuttyHandle);
                    string finalCommand = InterfaceControl.Info.OpeningCommand.TrimEnd() + "\n";
                    SendKeys.SendWait(finalCommand);
                }

                Resize(this, new EventArgs());
                base.Connect();
                ShowTerminalTitleOnTab();
                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.ConnectionFailed + Environment.NewLine + ex.Message);
                return false;
            }
            finally
            {
                // Otherwise PuTTY may still need the key: it reads it only when the server is known and answers.
                if (!started) StopServingPrivateKey();
            }
        }

        private void ShowTerminalTitleOnTab()
        {
            if (IsSshTunnel || PuttyHandle == IntPtr.Zero || !Properties.OptionsTabsPanelsPage.Default.UseTerminalTitleForTabs) return;
            if (InterfaceControl.Parent is ConnectionTab tab)
                _terminalTitle = new TerminalTitleOnTab(tab, PuttyHandle);
        }

        public override void Focus()
        {
            try
            {
                NativeMethods.SetForegroundWindow(PuttyHandle);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.PuttyFocusFailed + Environment.NewLine + ex.Message, true);
            }
        }

        protected override void Resize(object sender, EventArgs e)
        {
            try
            {
                if (InterfaceControl.Size == Size.Empty)
                    return;

                if (_isPuttyNg)
                {
                    // PuTTYNG 0.70.0.1 and later doesn't have any window borders
                    // Use ClientRectangle to account for padding (for connection frame color)
                    Rectangle clientRect = InterfaceControl.ClientRectangle;
                    NativeMethods.MoveWindow(PuttyHandle, clientRect.X, clientRect.Y, clientRect.Width, clientRect.Height, true);
                }
                else
                {
                    // For regular PuTTY, stretch the window to fill the container panel.
                    ResizeEmbeddedPutty();
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.PuttyResizeFailed + Environment.NewLine + ex.Message, true);
            }
        }

        public override void Close()
        {
            _terminalTitle?.Dispose();
            _terminalTitle = null;
            StopServingSshOtp();
            StopServingPrivateKey();
            CleanupEmbeddedPutty();

            try
            {
                if (PuttyProcess != null)
                {
                    PuttyProcess.Exited -= ProcessExited;
                }

                if (PuttyProcess?.HasExited == false)
                {
                    PuttyProcess.Kill();
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.PuttyKillFailed + Environment.NewLine + ex.Message, true);
            }

            try
            {
                PuttyProcess?.Dispose();
                PuttyProcess = null;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.PuttyDisposeFailed + Environment.NewLine + ex.Message, true);
            }

            base.Close();
        }

        public void ShowSettingsDialog()
        {
            try
            {
                NativeMethods.PostMessage(PuttyHandle, NativeMethods.WM_SYSCOMMAND, (IntPtr)IDM_RECONF, (IntPtr)0);
                NativeMethods.SetForegroundWindow(PuttyHandle);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.PuttyShowSettingsDialogFailed + Environment.NewLine + ex.Message, true);
            }
        }

        #endregion

        #region Enums

        protected enum Putty_Protocol
        {
            ssh = 0,
            telnet = 1,
            rlogin = 2,
            raw = 3,
            serial = 4
        }

        protected enum Putty_SSHVersion
        {
            ssh1 = 1,
            ssh2 = 2
        }

        #endregion

        #region AuthPlugin

        internal static bool UsesSshOtpAuthPlugin(ConnectionInfo info) =>
            info?.ExternalCredentialProvider == ExternalCredentialProvider.VaultOpenbao &&
            info.VaultOpenbaoSecretEngine == VaultOpenbaoSecretEngine.SSHOTP;

        /// <summary>
        /// Adds PuTTYNG's -auth-plugin option. The option takes exactly one argument: the whole command line of the plugin.
        /// </summary>
        internal static void AddAuthPluginArguments(CommandLineArguments arguments, string pluginPath, string username, string pipeName, int codePage)
        {
            string commandLine = BuildAuthPluginCommandLine(pluginPath, username, pipeName, codePage);
            arguments.Add("-auth-plugin");
            arguments.Add(commandLine);
        }

        /// <summary>
        /// Builds the command line which PuTTYNG hands unchanged to CreateProcess, so each part is quoted here for the
        /// argv of the plugin. Quoting it for PuTTYNG's own command line is a separate step, done by
        /// <see cref="CommandLineArguments"/>.
        /// </summary>
        /// <param name="codePage">The ANSI code page PuTTYNG converts its arguments to.</param>
        /// <exception cref="ArgumentException">A value cannot reach the plugin unchanged. The message does not contain the value.</exception>
        internal static string BuildAuthPluginCommandLine(string pluginPath, string username, string pipeName, int codePage)
        {
            ThrowIfPluginCannotReceive(pluginPath, "plugin path", codePage);
            ThrowIfPluginCannotReceive(username, "user name", codePage);
            ThrowIfPluginCannotReceive(pipeName, "pipe name", codePage);
            if (pluginPath.Length == 0 || pluginPath.Contains('"'))
                throw new ArgumentException("The plugin path is empty or contains a quotation mark.");

            // The program name ends at the closing quote, and backslashes do not escape anything in it.
            return $"\"{pluginPath}\" {QuotePluginArgument(username)} {QuotePluginArgument("--pipeName=" + pipeName)}";
        }

        // Microsoft C runtime rules. QuoteArgument also quotes an empty argument.
        private static string QuotePluginArgument(string argument) =>
            CommandLineArguments.QuoteArgument(CommandLineArguments.EscapeBackslashes(argument), argument.IndexOfAny([' ', '\t', '"']) >= 0);

        private static void ThrowIfPluginCannotReceive(string value, string name, int codePage)
        {
            ArgumentNullException.ThrowIfNull(value, name);
            if (value.IndexOfAny(['\0', '\r', '\n']) >= 0)
                throw new ArgumentException($"The {name} contains a null or line break character.");
            // Without this check the conversion could turn a look-alike character, e.g. U+FF02, into a quotation mark.
            if (!IsRepresentable(value, codePage))
                throw new ArgumentException($"The {name} contains characters which are not available in the system code page {codePage}.");
        }

        private static bool IsRepresentable(string value, int codePage)
        {
            if (value.Length == 0)
                return true;

            // UTF-8 accepts no flags. For other code pages, forbid mapping to similar characters ("best fit").
            uint flags = codePage == Encoding.UTF8.CodePage ? 0 : WcNoBestFitChars;
            byte[] bytes = new byte[value.Length * 4];
            int byteCount = WideCharToMultiByte((uint)codePage, flags, value, value.Length, bytes, bytes.Length, IntPtr.Zero, IntPtr.Zero);
            if (byteCount == 0)
                return false;

            char[] chars = new char[value.Length];
            int charCount = MultiByteToWideChar((uint)codePage, 0, bytes, byteCount, chars, chars.Length);
            return charCount == value.Length && value.AsSpan().SequenceEqual(chars);
        }

        /// <summary>
        /// The ANSI code page of a process without an activeCodePage manifest, such as PuTTYNG. The manifest of
        /// Huherko Remote selects UTF-8, so GetACP() in this process would not tell it.
        /// </summary>
        internal static int GetSystemAnsiCodePage()
        {
            using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Nls\CodePage");
            // If unknown, accept ASCII only.
            return int.TryParse(key?.GetValue("ACP") as string, out int codePage) ? codePage : Encoding.ASCII.CodePage;
        }

        private const uint WcNoBestFitChars = 0x400;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int WideCharToMultiByte(uint codePage, uint flags, string wideChars, int wideCharCount,
            [Out] byte[] bytes, int byteCount, IntPtr defaultChar, IntPtr usedDefaultChar);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, byte[] bytes, int byteCount,
            [Out] char[] wideChars, int wideCharCount);

        #endregion

        #region VaultOpenbaoUtils
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        internal static NamedPipeServerStream CreatePipeServer(string pipeName, int instances = 1) {
            var pipeSecurity = new PipeSecurity();
            using var identity = WindowsIdentity.GetCurrent();
            var sid = identity.Owner ?? identity.User ?? throw new InvalidOperationException("Unable to determine current user SID.");
            pipeSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            pipeSecurity.AddAccessRule(new PipeAccessRule(sid, PipeAccessRights.FullControl, AccessControlType.Allow));

            return NamedPipeServerStreamAcl.Create(
                pipeName: pipeName,
                direction: PipeDirection.InOut,
                maxNumberOfServerInstances: instances,
                transmissionMode: PipeTransmissionMode.Byte,
                options: PipeOptions.Asynchronous,
                inBufferSize: 0,
                outBufferSize: 0,
                pipeSecurity);
        }

        // How long the one-time password waits for PuTTY's authentication plugin. PuTTY starts the plugin only after
        // the host key is accepted, and the plugin asks for the password only when the server does, so the wait has to
        // cover the user answering PuTTY and a slow server. It ends sooner when the connection ends.
        internal static readonly TimeSpan SshOtpPipeTimeout = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Serves the one-time password to the authentication plugin: answers its ping, then writes the password in
        /// reply to a request which names the expected user, host and port.
        /// </summary>
        /// <param name="connectionEnded">Ends the wait without a warning.</param>
        internal static async Task ServeSshOtpAsync(string pipeName, string password, string username, string hostname,
                                                    int port, TimeSpan timeout, CancellationToken connectionEnded) {
            try {
                using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(connectionEnded);
                cts.CancelAfter(timeout);
                using NamedPipeServerStream server = CreatePipeServer(pipeName);
                await server.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, Utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
                using var writer = new StreamWriter(server, Utf8NoBom, bufferSize: 1024, leaveOpen: true) { AutoFlush = true };
                string? pingMessage = await reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
                if (pingMessage != "ping") throw new FormatException("Invalid ping from VaultOpenbao SSH OTP plugin");
                await writer.WriteLineAsync("pong".AsMemory(), cts.Token).ConfigureAwait(false);
                string? dataRequest = await reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
                if (dataRequest == null) {
                    // The plugin has ended, for example because the server accepted another way to log in.
                    Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                        "SSH OTP: the authentication plugin ended without asking for the one-time password.", true);
                    return;
                }
                var data = DeserializeData(dataRequest);
                if (data.Username != username || data.Hostname != hostname || data.Port != port)
                    throw new FormatException("Mismatched data request from VaultOpenbao SSH OTP plugin");
                await writer.WriteLineAsync(password.AsMemory(), cts.Token).ConfigureAwait(false);
            } catch (Exception) when (connectionEnded.IsCancellationRequested) {
                // The connection has ended, so nobody waits for the password.
            } catch (OperationCanceledException) {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    $"SSH OTP: PuTTY's authentication plugin did not fetch the one-time password within {timeout:g}. Connect again.");
            } catch (Exception ex) {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    $"SSH OTP: the exchange with PuTTY's authentication plugin failed. {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void StopServingSshOtp() {
            CancellationTokenSource? cancellation = Interlocked.Exchange(ref _sshOtpCancellation, null);
            if (cancellation == null) return;
            cancellation.Cancel();
            cancellation.Dispose();
        }

        private static (string Username, string Hostname, uint Port) DeserializeData(string data) {
            var strings = data.Split(':');
            if (strings.Length != 3) {
                throw new FormatException("Invalid data format");
            }
            return (
                Encoding.UTF8.GetString(Convert.FromBase64String(strings[0])),
                Encoding.UTF8.GetString(Convert.FromBase64String(strings[1])),
                uint.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(strings[2])))
            );
        }
        #endregion
    }
}