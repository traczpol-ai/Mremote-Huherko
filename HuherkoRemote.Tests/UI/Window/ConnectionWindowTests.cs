using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins;
using HuherkoRemote.UI;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Tabs;
using HuherkoRemote.UI.Window;
using NSubstitute;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;
using WeifenLuo.WinFormsUI.ThemeVS2015;

namespace HuherkoRemote.Tests.UI.Window
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class ConnectionWindowTests
    {
        [TestCase(ProtocolType.SSH1, true, true)]
        [TestCase(ProtocolType.SSH2, true, true)]
        [TestCase(ProtocolType.SSH1, false, false)]
        [TestCase(ProtocolType.SSH2, false, false)]
        [TestCase(ProtocolType.VNC, true, false)]
        [TestCase(ProtocolType.RDP, true, false)]
        public void CanTransferFile_NeedsAnSshConnectionAndTheTransferPlugin(ProtocolType protocol, bool pluginLoaded, bool expected)
        {
            IToolWindowPlugin plugin = Substitute.For<IToolWindowPlugin>();
            plugin.Id.Returns(ConnectionWindow.SshTransferPluginId);
            PluginService pluginService = pluginLoaded ? new PluginService([plugin]) : new PluginService();

            Assert.That(ConnectionWindow.CanTransferFile(protocol, pluginService), Is.EqualTo(expected));
        }

        [Test]
        public void ReconnectAll_WithATabWhoseProtocolHasNotAttached_ReconnectsOnlyTheAttachedTabs()
        {
            using var hostForm = new Form
            {
                Width = 800,
                Height = 600,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };

            var dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                DocumentStyle = DocumentStyle.DockingWindow,
                Theme = new VS2015LightTheme()
            };

            hostForm.Controls.Add(dockPanel);
            hostForm.Show();

            using var panelHost = new DockContent();
            using var connectionWindow = new ConnectionWindow(panelHost);
            connectionWindow.Show(dockPanel, DockState.Document);

            var connectedInfo = new ConnectionInfo { Name = "Connected" };
            ConnectionTab connectedTab = connectionWindow.AddConnectionTab(connectedInfo);
            ProtocolBase connectedProtocol = Substitute.For<ProtocolBase>();
            // As ProtocolBase.Initialize does once the protocol is up.
            connectedTab.Tag = new InterfaceControl(connectedTab, connectedProtocol, connectedInfo);

            // AddConnectionTab leaves the ConnectionInfo in Tag until the protocol attaches; this
            // tab is still connecting, or its protocol could not be created.
            connectionWindow.AddConnectionTab(new ConnectionInfo { Name = "Still connecting" });

            IConnectionInitiator initiator = Substitute.For<IConnectionInitiator>();

            connectionWindow.ReconnectAll(initiator);

            connectedProtocol.Received(1).Close();
            initiator.Received(1).OpenConnection(connectedInfo, ConnectionInfo.Force.DoNotJump);
            initiator.ReceivedWithAnyArgs(1).OpenConnection(default(ConnectionInfo));

            // A session with a login that is not saved has a copy of the connection. The one in the list is opened again,
            // with the login that the tab keeps.
            var copy = new ConnectionInfo { Name = "Connected" };
            var logins = new SessionLogins { IsOnlyForSession = true };
            var control = new InterfaceControl(connectedTab, connectedProtocol, copy) { OriginalInfo = connectedInfo, Logins = logins };
            connectedTab.Tag = control;
            initiator.ClearReceivedCalls();

            connectionWindow.ReconnectAll(initiator);

            initiator.Received(1).OpenConnection(connectedInfo, ConnectionInfo.Force.DoNotJump, logins: logins);
            Assert.That(control.ShownInfo, Is.SameAs(connectedInfo));
        }

        [Test]
        public void SwitchToOpenConnection_WithAnotherDocumentInThePanel_FindsTheConnectionTab()
        {
            using var hostForm = new Form
            {
                Width = 800,
                Height = 600,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };

            var dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                DocumentStyle = DocumentStyle.DockingWindow,
                Theme = new VS2015LightTheme()
            };

            hostForm.Controls.Add(dockPanel);
            hostForm.Show();

            using var panelHost = new DockContent();
            using var connectionWindow = new ConnectionWindow(panelHost);
            connectionWindow.Show(dockPanel, DockState.Document);

            // AppWindows.Show docks the Options window as a document of the General connection panel.
            using var otherDocument = new DockContent();
            otherDocument.Show(connectionWindow.connDock, DockState.Document);

            var openInfo = new ConnectionInfo { Name = "Open" };
            ConnectionTab openTab = connectionWindow.AddConnectionTab(openInfo);
            ProtocolBase openProtocol = Substitute.For<ProtocolBase>();
            openTab.Tag = new InterfaceControl(openTab, openProtocol, openInfo);
            openInfo.OpenConnections.Add(openProtocol);

            WindowList previousWindowList = Runtime.WindowList;
            Runtime.WindowList = [connectionWindow];
            try
            {
                Assert.That(new ConnectionInitiator().SwitchToOpenConnection(openInfo), Is.True);
            }
            finally
            {
                Runtime.WindowList = previousWindowList;
            }
        }

        [Test]
        public void SwitchToOpenConnection_WhileTheConnectionIsStillBeingOpened_FindsItsTab()
        {
            using var hostForm = new Form
            {
                Width = 800,
                Height = 600,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };

            var dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                DocumentStyle = DocumentStyle.DockingWindow,
                Theme = new VS2015LightTheme()
            };

            hostForm.Controls.Add(dockPanel);
            hostForm.Show();

            using var panelHost = new DockContent();
            using var connectionWindow = new ConnectionWindow(panelHost);
            connectionWindow.Show(dockPanel, DockState.Document);

            // While 1Password is read, the tab is there but the protocol is not attached to it yet.
            var openingInfo = new ConnectionInfo { Name = "Opening" };
            ConnectionTab openingTab = connectionWindow.AddConnectionTab(openingInfo);
            var initiator = new ConnectionInitiator();

            WindowList previousWindowList = Runtime.WindowList;
            Runtime.WindowList = [connectionWindow];
            try
            {
                Assert.That(initiator.SwitchToOpenConnection(openingInfo), Is.False);

                // As OpenConnection does once the tab is created
                var openingTabs = (Dictionary<ConnectionTab, ConnectionInfo>)typeof(ConnectionInitiator)
                    .GetField("_openingTabs", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(initiator);
                openingTabs.Add(openingTab, openingInfo);

                Assert.That(initiator.SwitchToOpenConnection(openingInfo), Is.True);
                Assert.That(initiator.SwitchToOpenConnection(new ConnectionInfo { Name = "Other" }), Is.False);

                // Closing the tab disposes it
                openingTab.Dispose();

                Assert.That(initiator.SwitchToOpenConnection(openingInfo), Is.False);
            }
            finally
            {
                Runtime.WindowList = previousWindowList;
            }
        }

        [Test]
        public void AClosedPanelNoLongerFollowsTheMainWindow()
        {
            using var hostForm = new Form
            {
                Width = 800,
                Height = 600,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };
            var dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                DocumentStyle = DocumentStyle.DockingWindow,
                Theme = new VS2015LightTheme()
            };
            hostForm.Controls.Add(dockPanel);
            hostForm.Show();
            using var panelHost = new DockContent();
            var connectionWindow = new ConnectionWindow(panelHost);
            connectionWindow.Show(dockPanel, DockState.Document);
            int resizes = 0;
            connectionWindow.ResizeBegin += (_, _) => resizes++;
            MethodInfo onResizeBegin = typeof(Form).GetMethod("OnResizeBegin", BindingFlags.NonPublic | BindingFlags.Instance)!;

            onResizeBegin.Invoke(FrmMain.Default, [EventArgs.Empty]);
            Assert.That(resizes, Is.EqualTo(1));

            connectionWindow.Dispose();
            onResizeBegin.Invoke(FrmMain.Default, [EventArgs.Empty]);
            // The main window is used by other tests too, and must not stay in the state of being resized.
            typeof(Form).GetMethod("OnResizeEnd", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(FrmMain.Default, [EventArgs.Empty]);
            Assert.That(resizes, Is.EqualTo(1));
        }

        [Test]
        public void ClosedPanelsAreReleasedFromMemory()
        {
            using var hostForm = new Form
            {
                Width = 800,
                Height = 600,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };
            var dockPanel = new DockPanel
            {
                Dock = DockStyle.Fill,
                DocumentStyle = DocumentStyle.DockingWindow,
                Theme = new VS2015LightTheme()
            };
            hostForm.Controls.Add(dockPanel);
            hostForm.Show();

            WeakReference[] panels = Enumerable.Range(0, 10).Select(_ => OpenAndClosePanel(dockPanel)).ToArray();
            for (int i = 0; i < 3; i++)
            {
                Application.DoEvents();
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            // The one that had the focus last can stay.
            Assert.That(panels.Count(panel => panel.IsAlive), Is.LessThanOrEqualTo(3));
        }

        // Not inlined, so that no local variable of the test keeps the panel.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference OpenAndClosePanel(DockPanel dockPanel)
        {
            var panelHost = new DockContent();
            var connectionWindow = new ConnectionWindow(panelHost, "Panel");
            // The theme keeps the menu that a tab gets, and a menu keeps the items that it has shown.
            connectionWindow.TabPageContextMenuStrip = connectionWindow.cmenTab;
            connectionWindow.Show(dockPanel, DockState.Document);
            Application.DoEvents();
            connectionWindow.cmenTab.Show(new Point(-10000, -10000));
            Application.DoEvents();
            connectionWindow.cmenTab.Close();
            connectionWindow.Close();
            connectionWindow.Dispose();
            panelHost.Dispose();
            return new WeakReference(connectionWindow);
        }
    }
}
