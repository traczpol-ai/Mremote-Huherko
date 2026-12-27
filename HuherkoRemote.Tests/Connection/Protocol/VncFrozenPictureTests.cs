using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Messages;
using HuherkoRemote.Tests.Load;
using NUnit.Framework;
using VncSharpCore;
using ProtocolType = HuherkoRemote.Connection.Protocol.ProtocolType;

namespace HuherkoRemote.Tests.Connection.Protocol;

[TestFixture]
public class VncPictureGuardTests
{
    private VncPictureGuard _guard;

    [SetUp]
    public void SetUp() => _guard = new VncPictureGuard();

    [Test]
    public void NothingHappensBeforeTheFirstPicture()
    {
        Assert.That(Enumerable.Range(0, 100).Select(_ => _guard.Check()), Is.All.EqualTo(VncPictureAction.None));
    }

    // Nothing changes on the screen, but every 15 seconds the program asks for all of it.
    [Test]
    public void AScreenWithoutChangesIsNotFrozen()
    {
        for (int i = 0; i < 1000; i++)
        {
            if (i % 3 == 0)
                _guard.PictureArrived();
            Assert.That(_guard.Check(), Is.EqualTo(VncPictureAction.None));
        }
    }

    [Test]
    public void AFrozenPictureIsAskedForAndThenReconnected()
    {
        _guard.PictureArrived();

        VncPictureAction[] actions = Enumerable.Range(0, VncPictureGuard.ChecksUntilFrozen).Select(_ => _guard.Check()).ToArray();

        Assert.That(actions[..4], Is.All.EqualTo(VncPictureAction.None));
        Assert.That(actions[4..^1], Is.All.EqualTo(VncPictureAction.AskForPicture));
        Assert.That(actions[^1], Is.EqualTo(VncPictureAction.Reconnect));
    }

    // With and without a picture after each new connection
    [TestCase(true)]
    [TestCase(false)]
    public void AttemptsEndAtTheLimit(bool newConnectionDraws)
    {
        _guard.PictureArrived();
        int reconnects = 0;
        int givenUp = 0;
        for (int i = 0; i < 1000; i++)
        {
            switch (_guard.Check())
            {
                case VncPictureAction.Reconnect:
                    reconnects++;
                    if (newConnectionDraws)
                        _guard.PictureArrived();
                    break;
                case VncPictureAction.GiveUp:
                    givenUp++;
                    _guard.PictureArrived();
                    break;
            }
        }

        Assert.That(reconnects, Is.EqualTo(VncPictureGuard.MaxReconnects));
        Assert.That(givenUp, Is.EqualTo(1));
    }

    [Test]
    public void ASessionThatWorksAgainGetsAllAttemptsBack()
    {
        _guard.PictureArrived();
        Freeze();
        Assert.That(_guard.Reconnects, Is.EqualTo(1));

        for (int i = 0; i <= VncPictureGuard.ChecksUntilFrozen; i++)
        {
            _guard.PictureArrived();
            _guard.Check();
        }

        _guard.PictureArrived();
        Assert.That(_guard.Reconnects, Is.Zero);
    }

    private void Freeze()
    {
        for (int i = 0; i < VncPictureGuard.ChecksUntilFrozen; i++)
            _guard.Check();
    }
}

/// <summary>
/// Sessions with a server inside the test. Its screen never changes, and the test does the checks of the timer itself without
/// waiting, which is the same as a picture that does not arrive any more.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class VncFrozenPictureTests
{
    private Form _form;
    private ProtocolVNC _protocol;
    private RemoteDesktop _desktop;
    private int _pictures;
    private int _connected;
    private int _disconnected;
    private int _closed;

    [TearDown]
    public void TearDown()
    {
        _form?.Dispose();
        Application.DoEvents();
    }

    [Test]
    public void AFrozenPictureIsConnectedAgainInTheSameTab()
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        Open(server, "");
        _protocol.ToggleSmartSize();
        bool isScaled = _protocol.SmartSize;

        Freeze();

        PumpUntil(() => _pictures > 0 && server.Sessions == 1);
        Assert.That(_desktop.IsConnected, Is.True);
        Assert.That(_protocol.SmartSize, Is.EqualTo(isScaled));
        Assert.That((_connected, _disconnected, _closed), Is.EqualTo((1, 0, 0)));
        Assert.That(Messages(MessageClass.WarningMsg), Has.Length.EqualTo(1), "The user is told.");
        Assert.That(Messages(MessageClass.ErrorMsg), Is.Empty);
    }

    [Test]
    public void AttemptsStopAtTheLimitAndTheTabStays()
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        Open(server, "");

        for (int i = 0; i < VncPictureGuard.MaxReconnects + 3; i++)
        {
            Freeze();
            PumpUntil(() => server.Sessions == 1 && (_pictures > 0 || i >= VncPictureGuard.MaxReconnects));
        }

        Assert.That(Messages(MessageClass.WarningMsg), Has.Length.EqualTo(VncPictureGuard.MaxReconnects));
        Assert.That(Messages(MessageClass.ErrorMsg), Has.Length.EqualTo(1));
        Assert.That(_desktop.IsConnected, Is.True);
        Assert.That(_closed, Is.Zero);
    }

    [Test]
    public void AfterTheUserHasClosedItNothingIsConnected()
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        Open(server, "");

        _protocol.Close();
        Freeze();
        PumpUntil(() => server.Sessions == 0 && _closed > 0);

        Assert.That(Messages(MessageClass.WarningMsg), Is.Empty);
    }

    [Test]
    public void APasswordThatIsNoLongerRightEndsTheSessionAfterOneAttempt()
    {
        using LoopbackServer server = LoopbackServer.VncWithPassword(acceptedClients: 1);
        Open(server, "test");

        for (int i = 0; i < 3; i++)
            Freeze();
        PumpUntil(() => _closed > 0 && server.Sessions == 0);

        Assert.That(_disconnected, Is.EqualTo(1));
        Assert.That(Messages(MessageClass.WarningMsg), Has.Length.EqualTo(1));
    }

    [Test]
    public void AServerThatIsGoneEndsTheSessionAfterOneAttempt()
    {
        LoopbackServer server = LoopbackServer.Vnc();
        Open(server, "");
        server.Dispose();

        for (int i = 0; i < 3; i++)
            Freeze();
        PumpUntil(() => _closed > 0);

        Assert.That(_disconnected, Is.EqualTo(1));
        Assert.That(Messages(MessageClass.WarningMsg), Has.Length.EqualTo(1));
        Assert.That(Messages(MessageClass.ErrorMsg), Has.Length.EqualTo(1));
    }

    [Test]
    public void AnEnteredPasswordIsAskedForOnlyOnce()
    {
        using LoopbackServer server = LoopbackServer.VncWithPassword(acceptedClients: 2);
        int asked = 0;
        Create(server, "");
        _desktop.GetPassword = () =>
        {
            asked++;
            return "test";
        };
        Connect(server);

        Freeze();

        PumpUntil(() => _pictures > 0 && server.Sessions == 1);
        Assert.That(asked, Is.EqualTo(1));
    }

    private void Open(LoopbackServer server, string password)
    {
        Create(server, password);
        Connect(server);
    }

    private void Create(LoopbackServer server, string password)
    {
        _pictures = _connected = _disconnected = _closed = 0;
        _form = new Form();
        var tab = new Panel();
        _form.Controls.Add(tab);
        var info = new ConnectionInfo { Protocol = ProtocolType.VNC, Hostname = "127.0.0.1", Port = server.Port, Password = password };
        _protocol = new ProtocolVNC();
        _protocol.InterfaceControl = new InterfaceControl(tab, _protocol, info);
        _protocol.Connected += _ => _connected++;
        _protocol.Disconnected += (_, _, _) => _disconnected++;
        _protocol.Closed += _ => Interlocked.Increment(ref _closed);
        Assert.That(_protocol.Initialize(), Is.True);
        _desktop = (RemoteDesktop)_protocol.InterfaceControl.Controls[0];
        _ = _desktop.Handle;
    }

    private void Connect(LoopbackServer server)
    {
        Assert.That(_protocol.Connect(), Is.True);
        _desktop.Invalidated += (_, _) => _pictures++;
        PumpUntil(() => _pictures > 0 && server.Sessions == 1);
        Runtime.MessageCollector.ClearMessages();
    }

    private void Freeze()
    {
        for (int i = 0; i < VncPictureGuard.ChecksUntilFrozen; i++)
            _protocol.CheckPicture();
        _pictures = 0;
    }

    private static string[] Messages(MessageClass messageClass) =>
        Runtime.MessageCollector.Messages.Where(message => message.Class == messageClass).Select(message => message.Text).ToArray();

    private static void PumpUntil(Func<bool> condition)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.That(elapsed.Elapsed.TotalSeconds, Is.LessThan(30));
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }
}
