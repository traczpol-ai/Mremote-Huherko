using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Credential.Personal;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using HuherkoRemote.UI.Tabs;
using WeifenLuo.WinFormsUI.Docking;
using System.Runtime.Versioning;

namespace HuherkoRemote.Connection
{
    [SupportedOSPlatform("windows")]
    public sealed partial class InterfaceControl
    {
        public ProtocolBase Protocol { get; set; }
        public ConnectionInfo Info { get; set; }
        // in case the connection is through a SSH tunnel the Info is a copy of original info with hostname and port number overwritten with localhost and local tunnel port
        // and the original Info is saved in the following variable
        public ConnectionInfo OriginalInfo { get; set; }
        // in case the connection is through a SSH tunnel the Info of the SSHTunnelConnection is also saved for reference in log messages etc.
        public ConnectionInfo SSHTunnelInfo { get; set; }

        /// <summary>
        /// Through an SSH tunnel: whether its local port still belongs to the tunnel. To be asked before every connection to it.
        /// </summary>
        internal Func<bool> IsTunnelReady { get; set; }

        /// <summary>What the user signed in with, if it is not saved with the connection. For opening the session again.</summary>
        internal SessionLogins Logins { get; set; }

        /// <summary>
        /// The connection in the tree. With a login of the user, the info is a copy as well, which must not show in the
        /// interface. A session through a tunnel shows its own name.
        /// </summary>
        internal ConnectionInfo ShownInfo => SSHTunnelInfo == null ? OriginalInfo ?? Info : Info;

        internal const int FrameWidth = 4;
        private readonly ConnectionFrameColor _frameColor;

        public InterfaceControl(Control parent, ProtocolBase protocol, ConnectionInfo info)
        {
            try
            {
                Protocol = protocol;
                Info = info;
                // Read once, because the width of the frame is reserved when the window is made
                _frameColor = info?.ConnectionFrameColor ?? ConnectionFrameColor.None;
                Parent = parent;
                Location = new Point(0, 0);
                Size = Parent.Size;
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                InitializeComponent();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    "Couldn\'t create new InterfaceControl" + Environment.NewLine +
                                                    ex.Message);
            }
        }

        /// <summary>
        /// The frame is not part of the client area. Inside the client area the window of the session, which
        /// fills it, covered the frame.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (_frameColor == ConnectionFrameColor.None) return;

            switch (m.Msg)
            {
                case NativeMethods.WM_NCCALCSIZE:
                    // Both forms of the message begin with the rectangle that becomes the client area
                    ClientEdges edges = Marshal.PtrToStructure<ClientEdges>(m.LParam);
                    if (edges.Right - edges.Left <= 2 * FrameWidth || edges.Bottom - edges.Top <= 2 * FrameWidth) return;
                    edges.Left += FrameWidth;
                    edges.Top += FrameWidth;
                    edges.Right -= FrameWidth;
                    edges.Bottom -= FrameWidth;
                    Marshal.StructureToPtr(edges, m.LParam, false);
                    break;
                case NativeMethods.WM_NCPAINT:
                    PaintFrame();
                    break;
            }
        }

        private void PaintFrame()
        {
            IntPtr deviceContext = NativeMethods.GetWindowDC(Handle);
            if (deviceContext == IntPtr.Zero) return;

            try
            {
                using Graphics graphics = Graphics.FromHdc(deviceContext);
                using SolidBrush brush = new(GetFrameColor(_frameColor));
                graphics.FillRectangle(brush, 0, 0, Width, FrameWidth);
                graphics.FillRectangle(brush, 0, Height - FrameWidth, Width, FrameWidth);
                graphics.FillRectangle(brush, 0, 0, FrameWidth, Height);
                graphics.FillRectangle(brush, Width - FrameWidth, 0, FrameWidth, Height);
            }
            finally
            {
                _ = NativeMethods.ReleaseDC(Handle, deviceContext);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ClientEdges
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private Color GetFrameColor(ConnectionFrameColor frameColor)
        {
            return frameColor switch
            {
                ConnectionFrameColor.Red => Color.FromArgb(220, 53, 69),      // Bootstrap danger red
                ConnectionFrameColor.Yellow => Color.FromArgb(255, 193, 7),   // Warning yellow
                ConnectionFrameColor.Green => Color.FromArgb(40, 167, 69),    // Success green
                ConnectionFrameColor.Blue => Color.FromArgb(0, 123, 255),     // Primary blue
                ConnectionFrameColor.Purple => Color.FromArgb(111, 66, 193),  // Purple
                _ => Color.Transparent
            };
        }

        public static InterfaceControl FindInterfaceControl(DockPanel DockPnl)
        {
            // instead of repeating the code, call the routine using ConnectionTab if called by DockPanel
            if (DockPnl.ActiveDocument is ConnectionTab ct)
                return FindInterfaceControl(ct);
            return null;
        }

        public static InterfaceControl FindInterfaceControl(ConnectionTab tab)
        {
            if (tab.Controls.Count < 1) return null;
            // if the tab has more than one controls and the second is an InterfaceControl than it must be a connection through SSH tunnel
            // and the first Control is the SSH tunnel connection and thus the second control must be returned.
            if (tab.Controls.Count > 1)
            {
                if (tab.Controls[1] is InterfaceControl ic1)
                    return ic1;
            }
            if (tab.Controls[0] is InterfaceControl ic0)
                return ic0;

            return null;
        }
    }
}