using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Messages;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Tabs;
using NSubstitute;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;
using WeifenLuo.WinFormsUI.ThemeVS2015;

namespace HuherkoRemote.Tests.Connection
{
    [TestFixture]
    public class ConnectionInitiatorTests
    {
        private ConnectionInitiator _connectionInitiator;
        private MessageCollector _messageCollector;

        [SetUp]
        public void Setup()
        {
            _connectionInitiator = new ConnectionInitiator();
            _messageCollector = Runtime.MessageCollector;
            _messageCollector.ClearMessages();
        }

        [TearDown]
        public void Teardown()
        {
            _messageCollector?.ClearMessages();
        }

        [Test]
        public void OpenConnection_WithEmptyHostname_AddsWarningMessage()
        {
            // Arrange
            var connectionInfo = new ConnectionInfo
            {
                Name = "Test Connection",
                Hostname = "", // Empty hostname
                Protocol = ProtocolType.RDP // RDP doesn't support blank hostname
            };

            // Act
            _connectionInitiator.OpenConnection(connectionInfo);

            // Assert - poll for message with timeout
            // ConnectionInitiator reports a missing hostname as a warning.
            var foundMessage = WaitForMessage(MessageClass.WarningMsg, timeoutMs: 1000);
            Assert.That(foundMessage, Is.Not.Null, "Expected a warning to be added");
            Assert.That(foundMessage.Text, Is.EqualTo("Cannot open connection: No hostname specified!"));
        }

        [Test]
        public void OpenConnection_WithNullHostname_AddsWarningMessage()
        {
            // Arrange
            var connectionInfo = new ConnectionInfo
            {
                Name = "Test Connection",
                Hostname = null, // Null hostname
                Protocol = ProtocolType.SSH2 // SSH doesn't support blank hostname
            };

            // Act
            _connectionInitiator.OpenConnection(connectionInfo);

            // Assert - poll for message with timeout
            // ConnectionInitiator reports a missing hostname as a warning.
            var foundMessage = WaitForMessage(MessageClass.WarningMsg, timeoutMs: 1000);
            Assert.That(foundMessage, Is.Not.Null, "Expected a warning to be added");
            Assert.That(foundMessage.Text, Is.EqualTo("Cannot open connection: No hostname specified!"));
        }

        [Test]
        public void OpenConnection_WithValidHostname_DoesNotAddHostnameError()
        {
            // Arrange
            var connectionInfo = new ConnectionInfo
            {
                Name = "Test Connection",
                // TEST-NET-1 (RFC 5737), reserved for documentation: the RDP connection the test
                // opens can't reach a real device, such as the router of the network it runs on.
                Hostname = "192.0.2.1",
                Protocol = ProtocolType.RDP
            };

            // Act
            _connectionInitiator.OpenConnection(connectionInfo);

            // Give a moment for any potential async operations
            System.Threading.Thread.Sleep(200);

            // Assert
            var hostnameErrors = _messageCollector.Messages
                .Where(m => m.Text == "Cannot open connection: No hostname specified!")
                .ToList();

            Assert.That(hostnameErrors, Is.Empty, 
                "Should not have hostname error when hostname is provided");
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ClosingAnAttemptThatNeverConnected_KeepsTheConnectedOneActive()
        {
            var connectionInfo = new ConnectionInfo { Name = "Test Connection", Hostname = "server.example" };
            using var parent = new Panel();
            ProtocolBase connected = NewProtocol(parent, connectionInfo);
            ProtocolBase neverConnected = NewProtocol(parent, connectionInfo);
            // As OpenConnection does once Connect succeeds.
            connectionInfo.OpenConnections.Add(connected);
            ActiveConnectionsList().Add(connectionInfo.ConstantID);

            RaiseClosed(neverConnected);

            Assert.That(_connectionInitiator.ActiveConnections, Does.Contain(connectionInfo.ConstantID));
            Assert.That(connectionInfo.OpenConnections.Count, Is.EqualTo(1));

            RaiseClosed(connected);

            Assert.That(_connectionInitiator.ActiveConnections, Does.Not.Contain(connectionInfo.ConstantID));
            Assert.That(connectionInfo.OpenConnections.Count, Is.Zero);
        }

        // The tool has no file name, so starting it only reports that.
        private const string ToolStarted = "ExternalApp.Start() failed: FileName cannot be blank.";

        [Test]
        [Apartment(ApartmentState.STA)]
        public void SwitchingToAnOpenConnectionDoesNotStartTheToolBeforeConnecting()
        {
            var tool = new ExternalTool("tool before connecting");
            var connectionInfo = new ConnectionInfo { Name = "Test Connection", Hostname = "server.example", PreExtApp = tool.DisplayName };
            using var form = new Form { Width = 400, Height = 300 };
            using var dockPanel = new DockPanel { Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow, Theme = new VS2015LightTheme() };
            form.Controls.Add(dockPanel);
            form.Show();
            using var tab = new ConnectionTab { protocolClose = true };
            tab.Show(dockPanel, DockState.Document);
            Runtime.ExternalToolsService.ExternalTools.Add(tool);
            // As OpenConnection does as soon as the connection has a tab.
            ((Dictionary<ConnectionTab, ConnectionInfo>)typeof(ConnectionInitiator)
                .GetField("_openingTabs", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(_connectionInitiator))[tab] = connectionInfo;
            try
            {
                _connectionInitiator.OpenConnection(connectionInfo);

                Assert.That(_messageCollector.Messages.Select(message => message.Text), Does.Not.Contain(ToolStarted));
            }
            finally
            {
                Runtime.ExternalToolsService.ExternalTools.Remove(tool);
            }
        }

        [Test]
        public void ANewConnectionStartsTheToolBeforeConnecting()
        {
            var tool = new ExternalTool("tool before connecting");
            // TEST-NET-1, as above.
            var connectionInfo = new ConnectionInfo { Name = "Test Connection", Hostname = "192.0.2.1", Protocol = ProtocolType.RDP, PreExtApp = tool.DisplayName };
            Runtime.ExternalToolsService.ExternalTools.Add(tool);
            try
            {
                _connectionInitiator.OpenConnection(connectionInfo);

                Assert.That(_messageCollector.Messages.Select(message => message.Text), Does.Contain(ToolStarted));
            }
            finally
            {
                Runtime.ExternalToolsService.ExternalTools.Remove(tool);
            }
        }

        private static ProtocolBase NewProtocol(Control parent, ConnectionInfo connectionInfo)
        {
            ProtocolBase protocol = Substitute.For<ProtocolBase>();
            protocol.InterfaceControl = new InterfaceControl(parent, protocol, connectionInfo) { OriginalInfo = connectionInfo };
            return protocol;
        }

        private List<string> ActiveConnectionsList() =>
            (List<string>)typeof(ConnectionInitiator)
                .GetField("_activeConnections", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(_connectionInitiator);

        // What Close does from its background thread
        private void RaiseClosed(ProtocolBase protocol) =>
            typeof(ConnectionInitiator)
                .GetMethod("Prot_Event_Closed", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(_connectionInitiator, [protocol]);

        /// <summary>
        /// Polls the message collector for a message of the specified class
        /// </summary>
        private IMessage WaitForMessage(MessageClass messageClass, int timeoutMs = 1000)
        {
            var startTime = DateTime.Now;
            while ((DateTime.Now - startTime).TotalMilliseconds < timeoutMs)
            {
                var message = _messageCollector.Messages
                    .FirstOrDefault(m => m.Class == messageClass);
                
                if (message != null)
                    return message;

                System.Threading.Thread.Sleep(50); // Poll every 50ms
            }
            return null;
        }
    }
}
