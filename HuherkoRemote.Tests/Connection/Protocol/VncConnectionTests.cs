using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.VNC;
using NUnit.Framework;
using VncSharpCore;
using Encoding = System.Text.Encoding;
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

    private VncServer _server;

    [SetUp]
    public void SetUp() => _server = new VncServer();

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
        Assert.That(reported.DesktopWidth, Is.EqualTo(VncServer.Width));
        Assert.That(reported.DesktopHeight, Is.EqualTo(VncServer.Height));
        Assert.That(reported.DesktopName, Is.EqualTo(VncServer.Name));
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

    // Speaks as much of RFB 3.8 as a client needs to connect without a password. The desktop never changes:
    // a request for the whole screen gets an update without rectangles, one for changes gets no answer.
    private sealed class VncServer : IDisposable
    {
        public const int Width = 64;
        public const int Height = 48;
        public const string Name = "test desktop";

        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _clients = [];
        private readonly ManualResetEventSlim _sessionEnded = new(false);

        public VncServer()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            new Thread(AcceptClients) { IsBackground = true }.Start();
        }

        public int Port { get; }

        public void DropClients()
        {
            lock (_clients)
            {
                _clients.ForEach(client => client.Dispose());
                _clients.Clear();
            }
        }

        // A session starts with the handshake, so the connection which only tests the port is none.
        public bool WaitForEndOfSession(TimeSpan timeout) => _sessionEnded.Wait(timeout);

        public void Dispose()
        {
            _listener.Stop();
            DropClients();
        }

        private void AcceptClients()
        {
            try
            {
                while (true)
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    lock (_clients)
                        _clients.Add(client);
                    new Thread(() => Serve(client)) { IsBackground = true }.Start();
                }
            }
            catch (Exception)
            {
                // The listener was stopped.
            }
        }

        private void Serve(TcpClient client)
        {
            bool inSession = false;
            try
            {
                using NetworkStream stream = client.GetStream();
                ShakeHands(stream);
                inSession = true;
                while (true)
                    AnswerMessage(stream);
            }
            catch (Exception)
            {
                // Either side closed the connection.
            }
            finally
            {
                client.Dispose();
                if (inSession)
                    _sessionEnded.Set();
            }
        }

        private static void ShakeHands(Stream stream)
        {
            stream.Write("RFB 003.008\n"u8);
            Read(stream, 12);
            stream.Write([1, 1]); // one security type: none
            Read(stream, 1);
            stream.Write([0, 0, 0, 0]); // accepted
            Read(stream, 1);
            stream.Write([0, Width, 0, Height]);
            // 32 bits per pixel, depth 24, little endian, true color, 8 bits per color at 16, 8 and 0, padding
            stream.Write([32, 24, 0, 1, 0, 255, 0, 255, 0, 255, 16, 8, 0, 0, 0, 0]);
            stream.Write([0, 0, 0, (byte)Name.Length]);
            stream.Write(Encoding.ASCII.GetBytes(Name));
        }

        private static void AnswerMessage(Stream stream)
        {
            switch (Read(stream, 1)[0])
            {
                case 0: // SetPixelFormat
                    Read(stream, 19);
                    break;
                case 2: // SetEncodings
                    byte[] header = Read(stream, 3);
                    Read(stream, 4 * (header[1] << 8 | header[2]));
                    break;
                case 3: // FramebufferUpdateRequest
                    bool onlyChanges = Read(stream, 9)[0] != 0;
                    if (!onlyChanges)
                        stream.Write([0, 0, 0, 0]);
                    break;
                case 4: // KeyEvent
                    Read(stream, 7);
                    break;
                case 5: // PointerEvent
                    Read(stream, 5);
                    break;
                default:
                    throw new InvalidDataException("The client sent a message which this server does not know.");
            }
        }

        private static byte[] Read(Stream stream, int count)
        {
            var bytes = new byte[count];
            stream.ReadExactly(bytes);
            return bytes;
        }
    }
}
