using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.UI.Forms;
using NUnit.Framework;
using ProtocolType = HuherkoRemote.Connection.Protocol.ProtocolType;

namespace HuherkoRemote.Tests.Connection.Protocol;

// A handler left behind by a connection that is not there throws at every clipboard change, and the
// handlers added after it are not called.
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class VncClipboardHandlerTests
{
    private NotAVncServer _server;
    private Form _form;
    private ProtocolVNC _protocol;

    [SetUp]
    public void SetUp()
    {
        _server = new NotAVncServer();
        _form = new Form();
        var tab = new Panel();
        _form.Controls.Add(tab);
        var info = new ConnectionInfo { Protocol = ProtocolType.VNC, Hostname = "127.0.0.1", Port = _server.Port, VNCRedirectClipboard = true };
        _protocol = new ProtocolVNC();
        _protocol.InterfaceControl = new InterfaceControl(tab, _protocol, info);
        Assert.That(_protocol.Initialize(), Is.True);
    }

    [TearDown]
    public void TearDown()
    {
        _form.Dispose();
        _server.Dispose();
    }

    [Test]
    public void AFailedConnectionLeavesNoClipboardHandler()
    {
        Assert.That(_protocol.Connect(), Is.False);
        Assert.That(ClipboardHandlers(), Is.Zero);

        Assert.That(_protocol.Connect(), Is.False);
        Assert.That(ClipboardHandlers(), Is.Zero);
    }

    [Test]
    public void AConnectionHasOneClipboardHandlerUntilItIsClosed()
    {
        ReportConnected();
        ReportConnected();
        Assert.That(ClipboardHandlers(), Is.EqualTo(1));

        _protocol.Close();

        Assert.That(ClipboardHandlers(), Is.Zero);
        WaitForTheEndOfClose();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TheOptionAlsoCoversTheClipboardOfTheServer(bool isShared)
    {
        _protocol.InterfaceControl.Info.VNCRedirectClipboard = isShared;

        Assert.That(_protocol.Initialize(), Is.True);

        var desktop = (VncSharpCore.RemoteDesktop)typeof(ProtocolVNC).GetProperty("Control", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_protocol);
        Assert.That(desktop.AcceptServerClipboard, Is.EqualTo(isShared));
    }

    [Test]
    public void AConnectionThatDoesNotShareTheClipboardDoesNotFollowIt()
    {
        _protocol.InterfaceControl.Info.VNCRedirectClipboard = false;

        ReportConnected();

        Assert.That(ClipboardHandlers(), Is.Zero);
    }

    // The handler of RemoteDesktop.ConnectComplete. VncSharpCore 1.2.1 cannot complete a connection (#3385),
    // so a server in the test would not get this far.
    private void ReportConnected()
    {
        typeof(ProtocolVNC)
            .GetMethod("VNCEvent_Connected", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(_protocol, [_protocol, EventArgs.Empty]);
    }

    private int ClipboardHandlers()
    {
        var handlers = (Delegate)typeof(FrmMain)
            .GetField("_clipboardChangedEvent", BindingFlags.Static | BindingFlags.NonPublic)!
            .GetValue(null);
        return handlers?.GetInvocationList().Count(handler => ReferenceEquals(handler.Target, _protocol)) ?? 0;
    }

    // Close disposes the controls on a thread of its own, which must not overlap with TearDown.
    private void WaitForTheEndOfClose()
    {
        SpinWait.SpinUntil(() =>
        {
            Application.DoEvents();
            return _protocol.InterfaceControl.IsDisposed;
        }, TimeSpan.FromSeconds(10));
    }

    // Accepts connections, so the test of the port succeeds, but answers with something that is not VNC.
    private sealed class NotAVncServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private volatile bool _stopped;

        public NotAVncServer()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            new Thread(Answer) { IsBackground = true }.Start();
        }

        public int Port { get; }

        public void Dispose()
        {
            _stopped = true;
            _listener.Stop();
        }

        private void Answer()
        {
            while (!_stopped)
            {
                try
                {
                    using TcpClient client = _listener.AcceptTcpClient();
                    client.GetStream().Write("HTTP/1.1 400 Bad Request\r\n\r\n"u8);
                }
                catch (Exception)
                {
                    // The client is gone already, or the listener was stopped.
                }
            }
        }
    }
}
