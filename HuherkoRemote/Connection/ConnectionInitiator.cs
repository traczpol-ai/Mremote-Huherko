using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Messages;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Properties;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Panels;
using HuherkoRemote.UI.Tabs;
using HuherkoRemote.UI.Window;
using WeifenLuo.WinFormsUI.Docking;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;

namespace HuherkoRemote.Connection
{
    [SupportedOSPlatform("windows")]
    public class ConnectionInitiator : IConnectionInitiator
    {
        private readonly PanelAdder _panelAdder = new();
        // Every protocol removes itself from its own thread when it closes, so several can do that at once
        private readonly List<string> _activeConnections = [];

        // The tabs of connections that are still being opened, before their protocol is attached, with the
        // connection from the tree that each one opens
        private readonly Dictionary<ConnectionTab, ConnectionInfo> _openingTabs = new();

        public IEnumerable<string> ActiveConnections
        {
            get
            {
                lock (_activeConnections)
                    return _activeConnections.ToArray();
            }
        }

        public bool SwitchToOpenConnection(ConnectionInfo connectionInfo)
        {
            InterfaceControl interfaceControl = FindConnectionContainer(connectionInfo);
            ConnectionTab connT;
            if (interfaceControl != null)
            {
                connT = (ConnectionTab)interfaceControl.FindForm();
            }
            else
            {
                // A connection that is still being opened, for instance while its credentials are read from
                // 1Password, has a tab but no InterfaceControl yet
                connT = _openingTabs.FirstOrDefault(opening => ReferenceEquals(opening.Value, connectionInfo) && !opening.Key.IsDisposed).Key;
                if (connT == null) return false;
            }

            connT?.Focus();
            connT?.Show(connT.DockPanel);
            return true;
        }

        public void OpenConnection(
            ContainerInfo containerInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow conForm = null,
            DockPane targetPane = null,
            int? targetContentIndex = null)
        {
            if (containerInfo == null || containerInfo.Children.Count == 0)
                return;

            foreach (ConnectionInfo child in containerInfo.Children)
            {
                if (child is ContainerInfo childAsContainer)
                    OpenConnection(childAsContainer, force, conForm, targetPane, targetContentIndex);
                else
                    OpenConnection(child, force, conForm, targetPane, targetContentIndex);
            }
        }

        // async is necessary so UI can update while OpenConnection waits for tunnel connection to get ready in case of connection through SSH tunnel
        public async void OpenConnection(
            ConnectionInfo connectionInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow conForm = null,
            DockPane targetPane = null,
            int? targetContentIndex = null,
            DockContent? targetPanePlaceholder = null,
            SessionLogins logins = null) =>
            await OpenConnectionAsync(connectionInfo, force, conForm, targetPane, targetContentIndex, targetPanePlaceholder, logins, null);

        /// <summary>
        /// How long a connection of the previous session can keep the others waiting. RDP gives up by itself after its timeout,
        /// and the SSH tunnel before it can take a minute.
        /// </summary>
        internal Func<TimeSpan> LongestAttempt { get; init; } = () => TimeSpan.FromSeconds(Math.Max(Settings.Default.ConRDPOverallConnectionTimeout, 20) + 90);

        public async Task<ReopenResult> ReopenConnectionAsync(ConnectionInfo connectionInfo, ReopenRequest request)
        {
            ReopenAttempt attempt = new(request);
            _ = OpenConnectionAsync(connectionInfo, ConnectionInfo.Force.None, null, null, null, null, null, attempt);
            while (!attempt.Result.IsCompleted)
            {
                TimeSpan left = LongestAttempt() - attempt.Elapsed;
                if (left <= TimeSpan.Zero)
                    attempt.Abandon();
                else
                    // While a window waits for the user, the rest stays the same and is counted from the start again.
                    await Task.WhenAny(attempt.Result, Task.Delay(left + TimeSpan.FromMilliseconds(50)));
            }

            return await attempt.Result;
        }

        /// <param name="attempt">For a connection of the previous session, otherwise null</param>
        private async Task OpenConnectionAsync(ConnectionInfo connectionInfo, ConnectionInfo.Force force, ConnectionWindow conForm, DockPane targetPane,
                                               int? targetContentIndex, DockContent targetPanePlaceholder, SessionLogins logins, ReopenAttempt attempt)
        {
            if (connectionInfo == null)
            {
                attempt?.OpeningHasEnded();
                return;
            }

            ConnectionTab openingTab = null;
            try
            {
                await Runtime.PluginService.ResolveConnectionAddressAsync(connectionInfo);
                if (attempt != null && (attempt.IsAbandoned || !await attempt.IsReadyAsync())) return;

                if (string.IsNullOrEmpty(connectionInfo.Hostname))
                {
                    if (!ProtocolFeature.SupportBlankHostname(connectionInfo.Protocol))
                    {
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.ConnectionOpenFailedNoHostname);
                        return;
                    }

                    if (string.IsNullOrEmpty(connectionInfo.Name))
                    {
                        connectionInfo.Name = "localhost";
                    }
                }

                if (!force.HasFlag(ConnectionInfo.Force.DoNotJump))
                {
                    if (SwitchToOpenConnection(connectionInfo))
                        return;
                }

                // First of all, because everything below follows what the file says.
                if (!ConnectionListTrust.Allow(connectionInfo))
                    return;

                // A login that is not saved with the connection gets into a copy of it for the session.
                // connectionInfoOriginal points to the connection in the tree in either case, for where it is needed later on.
                if (attempt is { Request.MayAsk: false } && NeedsAnswer(connectionInfo, force, attempt.Request.PanelName))
                {
                    attempt.End(ReopenResult.NeedsAnswer);
                    return;
                }

                using IDisposable questions = attempt?.WaitForUser();
                if (!PersonalLogins.Resolve(connectionInfo, FindSshTunnel(connectionInfo), force, logins, out SessionLogins sessionLogins))
                {
                    attempt?.End(ReopenResult.Cancelled);
                    return;
                }

                ConnectionInfo connectionInfoOriginal = connectionInfo;
                connectionInfo = PersonalLogins.Apply(connectionInfo, sessionLogins);

                // Before anything is read or connected. The copy does not read a secret if the user has typed the login.
                if (!VaultSecretConsent.Allow(connectionInfo, force, FindSshTunnel,
                                              () => Runtime.ConnectionsService.ConnectionTreeModel?.GetRecursiveChildList() ?? []))
                    return;

                // Only for a new session: the tool can start a VPN client, for example.
                StartPreConnectionExternalApp(connectionInfo);

                ProtocolFactory protocolFactory = new();
                string connectionPanel = attempt?.Request.PanelName ?? SetConnectionPanel(connectionInfo, force);
                if (string.IsNullOrEmpty(connectionPanel))
                {
                    attempt?.End(ReopenResult.Cancelled);
                    return;
                }

                questions?.Dispose();
                ConnectionWindow connectionForm = SetConnectionForm(conForm, connectionPanel, attempt?.Request.FloatingPanel);
                Control connectionContainer = null;

                // Handle connection through SSH tunnel:
                // in case of connection through SSH tunnel, connectionInfo gets cloned, so that modification of its name, hostname and port do not modify the original connection info
                PuttyBase puttyBaseSshTunnel = null;
                ConnectionInfo connectionInfoSshTunnel = null; // SSH tunnel connection info will be set if SSH tunnel connection is configured, can be found and connected.
                if (!string.IsNullOrEmpty(connectionInfoOriginal.SSHTunnelConnectionName))
                {
                    // Find the connection info specified as SSH tunnel in the connections tree
                    connectionInfoSshTunnel = getSSHConnectionInfoByName(Runtime.ConnectionsService.ConnectionTreeModel.RootNodes, connectionInfoOriginal.SSHTunnelConnectionName);
                    if (connectionInfoSshTunnel == null)
                    {
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.SshTunnelConfigProblem, connectionInfoOriginal.Name, connectionInfoOriginal.SSHTunnelConnectionName));
                        return;
                    }
                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        $"SSH Tunnel connection '{connectionInfoOriginal.SSHTunnelConnectionName}' configured for '{connectionInfoOriginal.Name}' found. Finding free local port for use as local tunnel port ...");
                    // determine a free local port to use as local tunnel port
                    System.Net.Sockets.TcpListener l = new(System.Net.IPAddress.Loopback, 0);
                    l.Start();
                    int localSshTunnelPort = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
                    l.Stop();
                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        $"{localSshTunnelPort} will be used as local tunnel port. Establishing SSH connection to '{connectionInfoSshTunnel.Hostname}' with additional tunnel options for target connection ...");

                    // clone SSH tunnel connection as tunnel options will be added to it, and those changes shall not be saved to the configuration
                    connectionInfoSshTunnel = PersonalLogins.Apply(connectionInfoSshTunnel, sessionLogins?.Tunnel).Clone();
                    connectionInfoSshTunnel.SSHOptions += " -L " + localSshTunnelPort + ":" + connectionInfoOriginal.Hostname + ":" + connectionInfoOriginal.Port;

                    // clone target connection info as its hostname will be changed to localhost and port to local tunnel port to establish connection through tunnel, and those changes shall not be saved to the configuration
                    connectionInfo = connectionInfo.Clone();
                    connectionInfo.Name += " via " + connectionInfoSshTunnel.Name;
                    connectionInfo.Hostname = "localhost";
                    connectionInfo.Port = localSshTunnelPort;

                    // connect the SSH connection to setup the tunnel
                    ProtocolBase protocolSshTunnel = protocolFactory.CreateProtocol(connectionInfoSshTunnel);
                    puttyBaseSshTunnel = protocolSshTunnel as PuttyBase;
                    if (puttyBaseSshTunnel == null)
                    {
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelIsNotPutty, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    puttyBaseSshTunnel.IsSshTunnel = true;
                    SetConnectionFormEventHandlers(protocolSshTunnel, connectionForm);
                    SetConnectionEventHandlers(protocolSshTunnel);
                    connectionContainer = SetConnectionContainer(connectionInfo, connectionForm, targetPane, targetContentIndex);
                    openingTab = AddOpeningTab(connectionContainer, connectionInfoOriginal);

                    // The UI thread stays free while credentials are read from 1Password (#3628), so the tab can be closed meanwhile.
                    // The protocol is attached to the tab only afterwards, so that nothing in the UI reaches it before Initialize.
                    await protocolSshTunnel.ReadExternalCredentialsAsync(connectionInfoSshTunnel);
                    if (connectionContainer.IsDisposed || CloseIfAbandoned(attempt, connectionContainer)) return;

                    BuildConnectionInterfaceController(connectionInfoSshTunnel, protocolSshTunnel, connectionContainer);
                    protocolSshTunnel.InterfaceControl.OriginalInfo = connectionInfoSshTunnel;

                    if (protocolSshTunnel.Initialize() == false)
                    {
                        protocolSshTunnel.Close();
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelNotInitialized, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    if (protocolSshTunnel.Connect() == false)
                    {
                        protocolSshTunnel.Close();
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelNotConnected, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        "Putty started for SSH connection for tunnel. Waiting for local tunnel port to become available ...");

                    // wait until SSH tunnel connection is ready, that is until PuTTY listens on the local port, but max 60 sec.
                    // The port was free only a moment ago. On a server with several users another program can have taken it since,
                    // and would get the connection with its password. So connecting to the port is no proof.
                    System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                    while (stopwatch.ElapsedMilliseconds < 60000)
                    {
                        if (CloseIfAbandoned(attempt, connectionContainer)) return;

                        // confirm that SSH connection is still active
                        // works only if putty is connfigured to always close window on exit
                        // else, if connection attempt fails, window remains open and putty process remains running, and we cannot know that connection is already doomed
                        // in this case the timeout will expire and the log message below will be created
                        // awkward for user as he has already acknowledged the putty popup some seconds again when the below notification comes....
                        if (!puttyBaseSshTunnel.isRunning())
                        {
                            protocolSshTunnel.Close();
                            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                                string.Format(Language.SshTunnelFailed, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                            return;
                        }

                        LocalPortState portState = puttyBaseSshTunnel.GetTunnelPortState(localSshTunnelPort);
                        if (portState == LocalPortState.Expected) break;
                        if (portState == LocalPortState.Other)
                        {
                            protocolSshTunnel.Close();
                            Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg,
                                string.Format(Language.SshTunnelPortTaken, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name, localSshTunnelPort));
                            return;
                        }

                        await System.Threading.Tasks.Task.Delay(200);
                    }

                    if (stopwatch.ElapsedMilliseconds >= 60000)
                    {
                        protocolSshTunnel.Close();
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelPortNotReadyInTime, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        "Local tunnel port is now available. Hiding putty display and setting up target connection via local tunnel port ...");

                    // hide the display of the SSH tunnel connection which has been shown until this time, such that password can be entered if required or errors be seen
                    // it stays invisible in the container however which will be reused for the actual connection and such that if the container is closed the SSH tunnel connection is closed as well
                    protocolSshTunnel.InterfaceControl.Hide();
                }

                ProtocolBase newProtocol = protocolFactory.CreateProtocol(connectionInfo);
                attempt?.Watch(newProtocol);
                SetConnectionFormEventHandlers(newProtocol, connectionForm);
                SetConnectionEventHandlers(newProtocol);
                // in case of connection through SSH tunnel the container is already defined and must be use, else it needs to be created here
                if (connectionContainer == null) connectionContainer = SetConnectionContainer(connectionInfo, connectionForm, targetPane, targetContentIndex);
                openingTab ??= AddOpeningTab(connectionContainer, connectionInfoOriginal);

                newProtocol.Force = force;

                // The UI thread stays free while credentials are read from 1Password (#3628), so the tab can be closed meanwhile.
                // The protocol is attached to the tab only afterwards, so that nothing in the UI reaches it before Initialize.
                await newProtocol.ReadExternalCredentialsAsync(connectionInfo);
                if (connectionContainer.IsDisposed || CloseIfAbandoned(attempt, connectionContainer)) return;

                BuildConnectionInterfaceController(connectionInfo, newProtocol, connectionContainer);
                // in case of connection through SSH tunnel the connectionInfo was modified but connectionInfoOriginal in all cases retains the original info
                // and is stored in interface control for further use
                newProtocol.InterfaceControl.OriginalInfo = connectionInfoOriginal;
                // SSH tunnel connection is stored in Interface Control to be used in log messages etc
                newProtocol.InterfaceControl.SSHTunnelInfo = connectionInfoSshTunnel;
                newProtocol.InterfaceControl.Logins = sessionLogins;
                if (puttyBaseSshTunnel != null)
                    newProtocol.InterfaceControl.IsTunnelReady = () => puttyBaseSshTunnel.GetTunnelPortState(connectionInfo.Port) == LocalPortState.Expected;

                if (newProtocol.Initialize() == false)
                {
                    newProtocol.Close();
                    return;
                }

                // Reading the credentials can take minutes, in which the tunnel can end and its port pass to another program.
                if (newProtocol.InterfaceControl.IsTunnelReady?.Invoke() == false)
                {
                    newProtocol.Close();
                    Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg,
                        string.Format(Language.SshTunnelPortTaken, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name, connectionInfo.Port));
                    return;
                }

                if (newProtocol.Connect() == false)
                {
                    newProtocol.Close();
                    return;
                }

                connectionInfoOriginal.OpenConnections.Add(newProtocol);
                // A copy has an ID of its own, which nobody would find in the list.
                lock (_activeConnections)
                    _activeConnections.Add(connectionInfoOriginal.ConstantID);
                attempt?.ConnectingHasStarted();
                FrmMain.Default.SelectedConnection = newProtocol.InterfaceControl.ShownInfo;
            }
            catch (ConnectionAddressException ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, ex.Message);
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnectionOpenFailed, ex.InnerException ?? ex);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnectionOpenFailed, ex);
            }
            finally
            {
                attempt?.OpeningHasEnded();
                if (openingTab != null)
                    _openingTabs.Remove(openingTab);
                if (targetPanePlaceholder is { IsDisposed: false })
                    targetPanePlaceholder.Close();
            }
        }

        internal static ConnectionInfo FindSshTunnel(ConnectionInfo connectionInfo) => string.IsNullOrEmpty(connectionInfo.SSHTunnelConnectionName)
            ? null
            : getSSHConnectionInfoByName(Runtime.ConnectionsService.ConnectionTreeModel?.RootNodes ?? [], connectionInfo.SSHTunnelConnectionName);

        // recursively traverse the tree to find ConnectionInfo of a specific name
        private static ConnectionInfo getSSHConnectionInfoByName(IEnumerable<ConnectionInfo> rootnodes, string SSHTunnelConnectionName)
        {
            ConnectionInfo result = null;
            foreach (ConnectionInfo node in rootnodes)
            {
                if (node is ContainerInfo container)
                {
                    result = getSSHConnectionInfoByName(container.Children, SSHTunnelConnectionName);
                }
                else
                {
                    if (node.Name == SSHTunnelConnectionName && (node.Protocol == ProtocolType.SSH1 || node.Protocol == ProtocolType.SSH2)) result = node;
                }
                if (result != null) break;
            }
            return result;
        }

        #region Private
        private static void StartPreConnectionExternalApp(ConnectionInfo connectionInfo)
        {
            if (connectionInfo.PreExtApp == "") return;
            Tools.ExternalTool extA = Runtime.ExternalToolsService.GetExtAppByName(connectionInfo.PreExtApp);
            extA?.Start(connectionInfo);
        }

        private static InterfaceControl FindConnectionContainer(ConnectionInfo connectionInfo)
        {
            if (connectionInfo.OpenConnections.Count <= 0) return null;
            for (int i = 0; i <= Runtime.WindowList.Count - 1; i++)
            {
                // the new structure is ConnectionWindow.Controls[0].ActiveDocument.Controls[0]
                //                                       DockPanel                  InterfaceControl
                if (!(Runtime.WindowList[i] is ConnectionWindow connectionWindow)) continue;
                if (connectionWindow.Controls.Count < 1) continue;
                if (!(connectionWindow.Controls[0] is DockPanel cwDp)) continue;
                foreach (IDockContent dockContent in cwDp.Documents)
                {
                    // A connection panel can also hold the Options window and plugin windows.
                    if (dockContent is not ConnectionTab tab) continue;
                    InterfaceControl ic = InterfaceControl.FindInterfaceControl(tab);
                    if (ic == null) continue;
                    if (ic.Info == connectionInfo || ic.OriginalInfo == connectionInfo)
                        return ic;
                }
            }

            return null;
        }

        private static bool NeedsAnswer(ConnectionInfo connectionInfo, ConnectionInfo.Force force, string panelName)
        {
            ConnectionInfo tunnel = FindSshTunnel(connectionInfo);
            return PersonalLogins.NeedsAnswer(connectionInfo, tunnel)
                || VaultSecretConsent.NeedsAnswer(connectionInfo, force, tunnel)
                || (string.IsNullOrEmpty(panelName) && Properties.OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg);
        }

        private static bool CloseIfAbandoned(ReopenAttempt attempt, Control connectionContainer)
        {
            if (attempt is not { IsAbandoned: true }) return false;
            if (connectionContainer is ConnectionTab { IsDisposed: false } tab)
            {
                tab.silentClose = true;
                tab.Close();
            }

            return true;
        }

        private static string SetConnectionPanel(ConnectionInfo connectionInfo, ConnectionInfo.Force force)
        {
            if (connectionInfo.Panel != "" && !force.HasFlag(ConnectionInfo.Force.OverridePanel) && !Properties.OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg)
                return connectionInfo.Panel;

            if (!Properties.OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg)
            {
                return PanelAdder.DefaultPanelName;
            }

            FrmChoosePanel frmPnl = new();
            return frmPnl.ShowDialog() == DialogResult.OK
                ? frmPnl.Panel
                : null;
        }

        private ConnectionWindow SetConnectionForm(ConnectionWindow conForm, string connectionPanel, FloatingPanelPlacement floating)
        {
            // The panel can have closed while the address was looked up
            ConnectionWindow connectionForm = conForm is { IsDisposed: false } ? conForm : Runtime.WindowList.FromString(connectionPanel) as ConnectionWindow;

            if (connectionForm == null)
            {
                connectionForm = _panelAdder.AddPanel(connectionPanel, showImmediately: floating == null);
                if (floating != null)
                    connectionForm.ShowFloating(FrmMain.Default.pnlDock, floating);
            }
            else
            {
                connectionForm.Show(FrmMain.Default.pnlDock);
            }

            connectionForm.Focus();
            return connectionForm;
        }

        private static Control SetConnectionContainer(ConnectionInfo connectionInfo, ConnectionWindow connectionForm, DockPane targetPane = null, int? targetContentIndex = null)
        {
            Control connectionContainer = connectionForm.AddConnectionTab(connectionInfo, targetPane, targetContentIndex);

            if (connectionInfo.Protocol != ProtocolType.IntApp) return connectionContainer;

            Tools.ExternalTool extT = Runtime.ExternalToolsService.GetExtAppByName(connectionInfo.ExtApp);

            if (extT == null) return connectionContainer;

            if (extT.Icon != null)
                ((ConnectionTab)connectionContainer).Icon = extT.Icon;

            return connectionContainer;
        }

        // Until OpenConnection is done with it, opening the connection again switches to this tab (SwitchToOpenConnection)
        private ConnectionTab AddOpeningTab(Control connectionContainer, ConnectionInfo connectionInfo)
        {
            if (connectionContainer is not ConnectionTab tab) return null;
            _openingTabs[tab] = connectionInfo;
            return tab;
        }

        private static void SetConnectionFormEventHandlers(ProtocolBase newProtocol, Form connectionForm)
        {
            newProtocol.Closed += ((ConnectionWindow)connectionForm).Prot_Event_Closed;
        }

        private void SetConnectionEventHandlers(ProtocolBase newProtocol)
        {
            newProtocol.Disconnected += Prot_Event_Disconnected;
            newProtocol.Connected += Prot_Event_Connected;
            newProtocol.Closed += Prot_Event_Closed;
            newProtocol.ErrorOccured += Prot_Event_ErrorOccured;
        }

        private static void BuildConnectionInterfaceController(ConnectionInfo connectionInfo,
                                                               ProtocolBase newProtocol,
                                                               Control connectionContainer)
        {
            newProtocol.InterfaceControl = new InterfaceControl(connectionContainer, newProtocol, connectionInfo);
        }

        #endregion

        #region Event handlers

        private static void Prot_Event_Disconnected(object sender, string disconnectedMessage, int? reasonCode)
        {
            try
            {
                ProtocolBase prot = (ProtocolBase)sender;
                MessageClass msgClass = MessageClass.InformationMsg;

                if (prot.InterfaceControl.Info.Protocol == ProtocolType.RDP)
                {
                    if (reasonCode > 3)
                    {
                        msgClass = MessageClass.WarningMsg;
                    }
                }

                string strHostname = prot.InterfaceControl.OriginalInfo.Hostname;
                if (prot.InterfaceControl.SSHTunnelInfo != null)
                {
                    strHostname += " via SSH Tunnel " + prot.InterfaceControl.SSHTunnelInfo.Name;
                }
                Runtime.MessageCollector.AddMessage(msgClass,
                                                    string.Format(
                                                                  Language.ProtocolEventDisconnected,
                                                                  disconnectedMessage,
                                                                  strHostname,
                                                                  prot.InterfaceControl.Info.Protocol.ToString()));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ProtocolEventDisconnectFailed, ex);
            }
        }

        private void Prot_Event_Closed(object sender)
        {
            try
            {
                ProtocolBase prot = (ProtocolBase)sender;
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.ConnenctionCloseEvent, true);
                string connDetail;
                if (prot.InterfaceControl.OriginalInfo.Hostname == "" && prot.InterfaceControl.Info.Protocol == ProtocolType.IntApp)
                    connDetail = prot.InterfaceControl.Info.ExtApp;
                else if (prot.InterfaceControl.OriginalInfo.Hostname != "")
                    connDetail = prot.InterfaceControl.OriginalInfo.Hostname;
                else
                    connDetail = "UNKNOWN";

                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.ConnenctionClosedByUser, connDetail, prot.InterfaceControl.Info.Protocol, Environment.UserName));
                // Only a protocol that connected is in both lists. One closed before that, because it could not
                // initialize or connect, shares the ID of any other attempt at the same connection that did
                // connect, and must not remove it.
                ProtocolList openConnections = prot.InterfaceControl.OriginalInfo.OpenConnections;
                if (openConnections.Contains(prot))
                {
                    openConnections.Remove(prot);
                    lock (_activeConnections)
                        _activeConnections.Remove(prot.InterfaceControl.OriginalInfo.ConstantID);
                }

                if (prot.InterfaceControl.Info.PostExtApp == "") return;
                Tools.ExternalTool extA = Runtime.ExternalToolsService.GetExtAppByName(prot.InterfaceControl.Info.PostExtApp);
                extA?.Start(PersonalLogins.Apply(prot.InterfaceControl.OriginalInfo, prot.InterfaceControl.Logins));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnenctionCloseEventFailed, ex);
            }
        }

        private static void Prot_Event_Connected(object sender)
        {
            ProtocolBase prot = (ProtocolBase)sender;
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.ConnectionEventConnected,
                                                true);
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                                                ConnectedText(prot.InterfaceControl.OriginalInfo, prot.InterfaceControl.Info));
        }

        // Without the description and the user field: passwords are kept there too, and this goes to the log and to syslog.
        internal static string ConnectedText(ConnectionInfo original, ConnectionInfo used) =>
            string.Format(Language.ConnectionEventConnectedDetail, original.Hostname, used.Protocol, Environment.UserName);

        private static void Prot_Event_ErrorOccured(object sender, string errorMessage, int? errorCode)
        {
            try
            {
                ProtocolBase prot = (ProtocolBase)sender;

                string msg = string.Format(
                                        Language.ConnectionEventErrorOccured,
                                        errorMessage,
                                        prot.InterfaceControl.OriginalInfo.Hostname,
                                        errorCode?.ToString() ?? "-");
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, msg);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnectionFailed, ex);
            }
        }

        #endregion
    }
}
