using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using VncSharpCore;
using ProtocolType = HuherkoRemote.Connection.Protocol.ProtocolType;

namespace HuherkoRemote.Tests.Connection.Protocol;

// The VncSharpCore 1.2.1 package had no cursor resource, so every connection failed after the handshake with
// "Value cannot be null. (Parameter 'stream')" (#3385). These tests connect to a small VNC server on the
// loopback interface which runs inside the test.
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class VncConnectionTests
{
    // Longer than the 15 seconds after which VncSharpCore gives up reading.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private VncTestServer _server;

    [SetUp]
    public void SetUp() => _server = new VncTestServer();

    [TearDown]
    public void TearDown() => _server.Dispose();

    [Test]
    public void TheLibraryContainsTheCursorOfAConnectedDesktop()
    {
        Assert.That(typeof(RemoteDesktop).Assembly.GetManifestResourceNames(),
                    Does.Contain("VncSharpCore.Resources.vnccursor.cur"));

        // The same call as in RemoteDesktop.SetState
        using var cursor = new Cursor(typeof(RemoteDesktop), "Resources.vnccursor.cur");
        Assert.That(cursor.Handle, Is.Not.EqualTo(IntPtr.Zero));
    }

    [Test]
    public void TheVncProtocolConnects()
    {
        using var form = new Form();
        var tab = new Panel();
        form.Controls.Add(tab);
        var info = new ConnectionInfo { Protocol = ProtocolType.VNC, Hostname = "127.0.0.1", Port = _server.Port };
        var protocol = new ProtocolVNC();
        protocol.InterfaceControl = new InterfaceControl(tab, protocol, info);
        int connected = 0;
        protocol.Connected += _ => connected++;
        Assert.That(protocol.Initialize(), Is.True);
        var desktop = (RemoteDesktop)protocol.InterfaceControl.Controls[0];
        _ = desktop.Handle;

        bool result = protocol.Connect();

        Assert.That(result, Is.True);
        Assert.That(connected, Is.EqualTo(1));
        Assert.That(desktop.IsConnected, Is.True);
    }

    [TestCase(ProtocolVNC.SmartSizeMode.SmartSNo, false)]
    [TestCase(ProtocolVNC.SmartSizeMode.SmartSAspect, true)]
    public void SmartSizeCanBeSwitchedDuringASession(ProtocolVNC.SmartSizeMode mode, bool scaledAtFirst)
    {
        using var form = new Form();
        var tab = new Panel();
        form.Controls.Add(tab);
        var info = new ConnectionInfo { Protocol = ProtocolType.VNC, Hostname = "127.0.0.1", Port = _server.Port, VNCSmartSizeMode = mode };
        var protocol = new ProtocolVNC();
        protocol.InterfaceControl = new InterfaceControl(tab, protocol, info);
        protocol.Initialize();
        var desktop = (RemoteDesktop)protocol.InterfaceControl.Controls[0];
        _ = desktop.Handle;
        Assert.That(protocol.Connect(), Is.True);
        Assert.That(protocol.SmartSize, Is.EqualTo(scaledAtFirst));

        foreach (bool scaled in new[] { !scaledAtFirst, scaledAtFirst })
        {
            protocol.ToggleSmartSize();

            Assert.That(protocol.SmartSize, Is.EqualTo(scaled));
            Assert.That(desktop.Scaled, Is.EqualTo(scaled));
            Assert.That(desktop.AutoScroll, Is.EqualTo(!scaled), "Only a desktop in its own size is scrolled.");
            Assert.That(desktop.IsConnected, Is.True);
        }
    }

    [Test]
    public void AnAttemptThatTimedOutDoesNotAffectTheNextOne()
    {
        int closedPort = GetClosedPort();

        for (int i = 0; i < 20; i++)
        {
            Assert.That(() => ProtocolVNC.TestConnect("127.0.0.1", closedPort, 10),
                        Throws.InstanceOf<TimeoutException>().Or.InstanceOf<SocketException>());
            Assert.That(() => ProtocolVNC.TestConnect("127.0.0.1", _server.Port, 10_000), Throws.Nothing);
        }
    }

    [Test]
    public void AClosedPortIsReportedAsAnError()
    {
        int closedPort = GetClosedPort();

        Assert.That(() => ProtocolVNC.TestConnect("127.0.0.1", closedPort, 30_000), Throws.InstanceOf<SocketException>());
    }

    [Test]
    public void AConnectionReportsTheRemoteDesktop()
    {
        using RemoteDesktop desktop = CreateDesktop();
        ConnectEventArgs reported = null;
        desktop.ConnectComplete += (_, args) => reported = args;

        desktop.Connect("127.0.0.1");

        Assert.That(desktop.IsConnected, Is.True);
        Assert.That(reported, Is.Not.Null);
        Assert.That(reported.DesktopWidth, Is.EqualTo(VncTestServer.Width));
        Assert.That(reported.DesktopHeight, Is.EqualTo(VncTestServer.Height));
        Assert.That(reported.DesktopName, Is.EqualTo(VncTestServer.Name));
    }

    [Test]
    public void AfterTheServerDropsTheConnectionTheDesktopCanConnectAgain()
    {
        using RemoteDesktop desktop = CreateDesktop();
        int connected = 0;
        int lost = 0;
        desktop.ConnectComplete += (_, _) => connected++;
        desktop.ConnectionLost += (_, _) => lost++;
        desktop.Connect("127.0.0.1");

        _server.DropClients();
        PumpMessagesUntil(() => lost > 0);

        Assert.That(lost, Is.EqualTo(1));
        Assert.That(desktop.IsConnected, Is.False);

        desktop.Connect("127.0.0.1");

        Assert.That(connected, Is.EqualTo(2));
        Assert.That(desktop.IsConnected, Is.True);
    }

    [Test]
    public void DisposingAConnectedDesktopClosesTheConnection()
    {
        RemoteDesktop desktop = CreateDesktop();
        try
        {
            desktop.Connect("127.0.0.1");
            Assert.That(desktop.IsConnected, Is.True);
        }
        finally
        {
            desktop.Dispose();
        }

        Assert.That(_server.WaitForEndOfSession(Patience), Is.True, "the connection is still open");
    }

    private static int GetClosedPort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private RemoteDesktop CreateDesktop()
    {
        var desktop = new RemoteDesktop { VncPort = _server.Port };
        // The thread which reads from the server calls the control through its window.
        _ = desktop.Handle;
        return desktop;
    }

    private static void PumpMessagesUntil(Func<bool> condition)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (!condition() && elapsed.Elapsed < Patience)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }
}
