using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class ProtocolCloseTests
{
    [Test]
    public void ClosingTheTabAtTheSameTimeIsNoError()
    {
        Runtime.MessageCollector.ClearMessages();
        using var form = new Form();
        var tab = new Panel();
        form.Controls.Add(tab);
        var protocol = new TestProtocol();
        protocol.InterfaceControl = new InterfaceControl(tab, protocol, new ConnectionInfo());
        Assert.That(protocol.Initialize(), Is.True);
        _ = protocol.InterfaceControl.Handle;
        using var closing = new ManualResetEventSlim();
        protocol.Closed += _ => closing.Set();

        protocol.Close();
        Assert.That(closing.Wait(TimeSpan.FromSeconds(30)), Is.True);
        // The other thread now asks this one to dispose the controls. No messages are handled here, so it has to wait.
        Thread.Sleep(500);
        form.Dispose();
        Thread.Sleep(500);

        Assert.That(protocol.InterfaceControl.IsDisposed, Is.True);
        Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Text), Is.Empty);
    }

    private sealed class TestProtocol : ProtocolBase
    {
        public TestProtocol() => Control = new Panel();
    }
}
