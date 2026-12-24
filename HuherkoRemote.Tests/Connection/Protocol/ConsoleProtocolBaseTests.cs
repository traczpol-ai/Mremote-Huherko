using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.PowerShell;
using HuherkoRemote.Connection.Protocol.Terminal;
using HuherkoRemote.Connection.Protocol.WSL;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class ConsoleProtocolBaseTests
{
    private Form _form;
    private Panel _tab;

    [SetUp]
    public void SetUp()
    {
        _form = new Form { Size = new Size(800, 600) };
        _tab = new Panel { Size = new Size(640, 480) };
        _form.Controls.Add(_tab);
    }

    [TearDown]
    public void TearDown() => _form.Dispose();

    private static IEnumerable<TestCaseData> ConsoleProtocols()
    {
        yield return new TestCaseData((Func<ProtocolBase>)(() => new ProtocolWSL(new ConnectionInfo()))).SetArgDisplayNames("WSL");
        yield return new TestCaseData((Func<ProtocolBase>)(() => new ProtocolPowerShell(new ConnectionInfo()))).SetArgDisplayNames("PowerShell");
        yield return new TestCaseData((Func<ProtocolBase>)(() => new ProtocolTerminal(new ConnectionInfo()))).SetArgDisplayNames("Terminal");
    }

    [TestCaseSource(nameof(ConsoleProtocols))]
    public void TheConsoleIsAnOrdinaryControlWhichFillsThePanel(Func<ProtocolBase> create)
    {
        ProtocolBase protocol = create();
        InterfaceControl panel = Attach(protocol);

        Assert.That(protocol.Initialize(), Is.True);

        Assert.That(panel.Controls, Has.Count.EqualTo(1));
        Assert.That(panel.Controls[0], Is.InstanceOf<ConsoleControl.ConsoleControl>());
        Assert.That(panel.Controls[0].Dock, Is.EqualTo(DockStyle.Fill));
        panel.PerformLayout();
        Assert.That(panel.Controls[0].Bounds, Is.EqualTo(panel.DisplayRectangle));
    }

    [Test]
    public void DisposingThePanelStopsTheProcess()
    {
        var protocol = new SleepingProtocol();
        InterfaceControl panel = Attach(protocol);
        Assert.That(protocol.Initialize(), Is.True);
        Process process = null;
        try
        {
            process = protocol.Start();
            Assert.That(process, Is.Not.Null);
            Assert.That(panel.Controls[0].IsHandleCreated, Is.True);
            Assert.That(process.HasExited, Is.False);

            panel.Dispose();

            Assert.That(process.WaitForExit(30000), Is.True, "the process is still running");
        }
        finally
        {
            if (process is { HasExited: false }) process.Kill();
        }
    }

    private InterfaceControl Attach(ProtocolBase protocol)
    {
        protocol.InterfaceControl = new InterfaceControl(_tab, protocol, new ConnectionInfo());
        return protocol.InterfaceControl;
    }

    // A console protocol whose process only waits.
    private sealed class SleepingProtocol : ConsoleProtocolBase
    {
        protected override Color BackgroundColor => Color.Black;

        public Process Start()
        {
            string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            StartConsoleProcess(powershell, "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 120\"");
            return ConsoleView.ProcessInterface.Process;
        }
    }
}
