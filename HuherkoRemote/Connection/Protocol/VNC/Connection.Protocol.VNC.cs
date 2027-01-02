using System;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Net.Sockets;
using HuherkoRemote.App;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Security;

// ReSharper disable ArrangeAccessorOwnerBody


namespace HuherkoRemote.Connection.Protocol.VNC
{
    [SupportedOSPlatform("windows")]
    public class ProtocolVNC : ProtocolBase
    {
        #region Private Declarations

        private VncSharpCore.RemoteDesktop _vnc;
        private ConnectionInfo _info;
        private readonly VncPictureGuard _pictureGuard = new();
        private System.Windows.Forms.Timer _pictureTimer;
        private string _enteredPassword;
        private bool _isReconnecting;
        private bool _isClosing;

        #endregion

        #region Public Methods

        public ProtocolVNC()
        {
            Control = new VncSharpCore.RemoteDesktop();
        }

        public override bool Initialize()
        {
            base.Initialize();

            try
            {
                _vnc = Control as VncSharpCore.RemoteDesktop;
                _info = InterfaceControl.Info;
                _vnc.VncPort = _info.Port;
                _vnc.AcceptServerClipboard = _info.VNCRedirectClipboard;

                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncSetPropsFailed + Environment.NewLine + ex.Message,
                                                    true);
                return false;
            }
        }
 
        public override bool Connect()
        {
            SetEventHandlers();
            try
            {
                TestConnect(_info.Hostname, _info.Port, 500);
                _vnc.Connect(_info.Hostname, _info.VNCViewOnly, _info.VNCSmartSizeMode != SmartSizeMode.SmartSNo);
            }
            catch (Exception ex)
            {
                // The connection can also fail after ConnectComplete.
                StopFollowingClipboard();
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.ConnectionOpenFailed + Environment.NewLine +
                                                    ex.Message);
                return false;
            }

            return true;
        }

        public override void Disconnect()
        {
            StopWatchingPicture();
            try
            {
                _vnc.Disconnect();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncConnectionDisconnectFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        // Closing the tab ends here without ConnectionLost.
        public override void Close()
        {
            StopWatchingPicture();
            StopFollowingClipboard();
            base.Close();
        }

        public void SendSpecialKeys(SpecialKeys Keys)
        {
            try
            {
                // ReSharper disable once SwitchStatementMissingSomeCases
                switch (Keys)
                {
                    case SpecialKeys.CtrlAltDel:
                        _vnc.SendSpecialKeys(VncSharpCore.SpecialKeys.CtrlAltDel);
                        break;
                    case SpecialKeys.CtrlEsc:
                        _vnc.SendSpecialKeys(VncSharpCore.SpecialKeys.CtrlEsc);
                        break;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncSendSpecialKeysFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        /// <summary>Whether the remote desktop is scaled to the size of the tab, for this session only.</summary>
        public bool SmartSize => _vnc.Scaled;

        public void ToggleSmartSize()
        {
            try
            {
                _vnc.Scaled = !_vnc.Scaled;
                // Changing Scaled turns scrolling on in both modes, and a scaled desktop fits without it.
                _vnc.AutoScroll = !_vnc.Scaled;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncToggleSmartSizeFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        public void StartFileTransfer()
        {
            throw new NotImplementedException();
        }

        public void RefreshScreen()
        {
            try
            {
                _vnc.FullScreenUpdate();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncRefreshFailed + Environment.NewLine + ex.Message,
                                                    true);
            }
        }

        #endregion

        #region Private Methods

        private void SetEventHandlers()
        {
            try
            {
                _vnc.ConnectComplete += VNCEvent_Connected;
                _vnc.ConnectionLost += VNCEvent_Disconnected;
                // Raised for every part of the screen that arrives. There is no event for that alone.
                _vnc.Invalidated += VNCEvent_Invalidated;
                if (!Force.HasFlag(ConnectionInfo.Force.NoCredentials) && _info?.Password?.Length > 0)
                {
                    _vnc.GetPassword = VNCEvent_Authenticate;
                }
                else
                {
                    // A new connection for a frozen picture must not ask for the password again.
                    VncSharpCore.AuthenticateDelegate askUser = _vnc.GetPassword;
                    _vnc.GetPassword = () => _enteredPassword ??= askUser();
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncSetEventHandlersFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        private void WatchPicture()
        {
            if (_pictureTimer != null) return;
            _pictureTimer = new System.Windows.Forms.Timer { Interval = VncPictureGuard.SecondsBetweenChecks * 1000 };
            _pictureTimer.Tick += (_, _) => CheckPicture();
            _pictureTimer.Start();
        }

        // For good: the session has ended or the user has closed it.
        private void StopWatchingPicture()
        {
            _isClosing = true;
            _pictureTimer?.Dispose();
        }

        /// <summary>Called by a timer while the session is open.</summary>
        internal void CheckPicture()
        {
            // Not after the end of the session, which has its own message and closes the tab
            if (_isClosing || _isReconnecting || _vnc.IsDisposed || !_vnc.IsConnected) return;

            switch (_pictureGuard.Check())
            {
                case VncPictureAction.AskForPicture:
                    // Otherwise only asked for when nothing arrives, and a server can send sounds or its clipboard
                    _vnc.FullScreenUpdate();
                    break;
                case VncPictureAction.Reconnect:
                    ReconnectFrozenPicture();
                    break;
                case VncPictureAction.GiveUp:
                    Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                        string.Format(Language.VncPictureStaysFrozen, _info.Hostname, VncPictureGuard.MaxReconnects));
                    break;
            }
        }

        // Once for each call. An attempt that fails ends the session, as any lost connection does.
        private void ReconnectFrozenPicture()
        {
            Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg,
                                                string.Format(Language.VncPictureFrozen, _info.Hostname,
                                                              VncPictureGuard.SecondsBetweenChecks * VncPictureGuard.ChecksUntilFrozen,
                                                              _pictureGuard.Reconnects, VncPictureGuard.MaxReconnects));
            // The user can have changed it in this session.
            bool isScaled = _vnc.Scaled;
            _isReconnecting = true;
            try
            {
                StopFollowingClipboard();
                _vnc.Disconnect();
                TestConnect(_info.Hostname, _info.Port, 500);
                _vnc.Connect(_info.Hostname, _info.VNCViewOnly, isScaled);
                _vnc.AutoScroll = !isScaled;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.ConnectionOpenFailed + Environment.NewLine + ex.Message);
            }
            finally
            {
                _isReconnecting = false;
            }

            // Also when the server does not accept the password any more, which is no exception
            if (!_vnc.IsConnected)
                VNCEvent_Disconnected(this, EventArgs.Empty);
        }

        /// <summary>Throws when the port does not accept a connection in time.</summary>
        internal static void TestConnect(string hostName, int port, int timeoutMSec)
        {
            using TcpClient client = new();
            Task connecting = client.ConnectAsync(hostName, port);

            if (Task.WaitAny([connecting], timeoutMSec) < 0)
            {
                // The attempt ends when the client is disposed. Its error is of no interest any more.
                _ = connecting.ContinueWith(task => task.Exception, CancellationToken.None,
                                            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                throw new TimeoutException($"Connection timed out to host {hostName} on port {port}");
            }

            connecting.GetAwaiter().GetResult();
        }

        #endregion

        #region Private Events & Handlers

        private void VNCEvent_Connected(object sender, EventArgs e)
        {
            FollowClipboard();
            if (_isReconnecting) return;

            WatchPicture();
            Event_Connected(this);
            _vnc.AutoScroll = _info.VNCSmartSizeMode == SmartSizeMode.SmartSNo;
        }

        private void VNCEvent_Invalidated(object sender, System.Windows.Forms.InvalidateEventArgs e)
        {
            // Connecting and disconnecting draw too.
            if (!_isReconnecting && _vnc.IsConnected)
                _pictureGuard.PictureArrived();
        }

        private void VNCEvent_Disconnected(object sender, EventArgs e)
        {
            if (_isReconnecting) return;

            StopFollowingClipboard();
            Event_Disconnected(this, @"VncSharp Disconnected.", null);
            Close();
        }

        // Only while connected: without a connection FillServerClipboard throws, which also keeps the
        // clipboard change from the handlers after this one.
        private void FollowClipboard()
        {
            StopFollowingClipboard();
            if (!_info.VNCRedirectClipboard) return;
            FrmMain.ClipboardChanged += VNCEvent_ClipboardChanged;
        }

        private void StopFollowingClipboard()
        {
            FrmMain.ClipboardChanged -= VNCEvent_ClipboardChanged;
        }

        private void VNCEvent_ClipboardChanged()
        {
            _vnc.FillServerClipboard();
        }

        private string VNCEvent_Authenticate()
        {
            //return _info.Password.ConvertToUnsecureString();
            return _info.Password;
        }

        #endregion

        #region Enums

        public enum Defaults
        {
            Port = 5900
        }

        public enum SpecialKeys
        {
            CtrlAltDel,
            CtrlEsc
        }

        public enum Compression
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.NoCompression))]
            CompNone = 99,
            [Description("0")] Comp0 = 0,
            [Description("1")] Comp1 = 1,
            [Description("2")] Comp2 = 2,
            [Description("3")] Comp3 = 3,
            [Description("4")] Comp4 = 4,
            [Description("5")] Comp5 = 5,
            [Description("6")] Comp6 = 6,
            [Description("7")] Comp7 = 7,
            [Description("8")] Comp8 = 8,
            [Description("9")] Comp9 = 9
        }

        public enum Encoding
        {
            [Description("Raw")] EncRaw,
            [Description("RRE")] EncRRE,
            [Description("CoRRE")] EncCorre,
            [Description("Hextile")] EncHextile,
            [Description("Zlib")] EncZlib,
            [Description("Tight")] EncTight,
            [Description("ZlibHex")] EncZLibHex,
            [Description("ZRLE")] EncZRLE
        }

        public enum AuthMode
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.Vnc))]
            AuthVNC,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Windows))]
            AuthWin
        }

        public enum ProxyType
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.None))]
            ProxyNone,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Http))]
            ProxyHTTP,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Socks5))]
            ProxySocks5,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.UltraVncRepeater))]
            ProxyUltra
        }

        public enum Colors
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.Normal))]
            ColNormal,
            [Description("8-bit")] Col8Bit
        }

        public enum SmartSizeMode
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.NoSmartSize))]
            SmartSNo,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Free))]
            SmartSFree,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Aspect))]
            SmartSAspect
        }

        #endregion
    }
}
