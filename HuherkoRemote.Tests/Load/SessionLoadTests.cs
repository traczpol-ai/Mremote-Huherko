using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Properties;
using HuherkoRemote.UI;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Tabs;
using HuherkoRemote.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Tests.Load;

/// <summary>
/// Opens and closes sessions the way the program does, with its ConnectionInitiator, panels and tabs. The dock panel of the
/// main window is moved to a window outside the screen, because the main window itself would load the files of the user.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public partial class SessionLoadTests : LoadTest
{
    private Form _host;
    private Control _dockParent;
    private int _confirmClose;
    private string _puttyPath;

    [OneTimeSetUp]
    public void ShowTheDockPanel()
    {
        _confirmClose = Settings.Default.ConfirmCloseConnection;
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.Never;
        _puttyPath = PuttyBase.PuttyPath;
        PuttyBase.PuttyPath = Path.Combine(TestContext.CurrentContext.TestDirectory, "PuTTYNG.exe");
        Runtime.WindowList ??= [];
        DockPanel dockPanel = FrmMain.Default.pnlDock;
        _dockParent = dockPanel.Parent;
        _host = new Form
        {
            ClientSize = new System.Drawing.Size(1000, 700),
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new System.Drawing.Point(-10000, -10000)
        };
        _host.Controls.Add(dockPanel);
        _host.Show();
    }

    [OneTimeTearDown]
    public void HideTheDockPanel()
    {
        if (_host == null) return;
        _dockParent.Controls.Add(FrmMain.Default.pnlDock);
        _host.Dispose();
        PuttyBase.PuttyPath = _puttyPath;
        Settings.Default.ConfirmCloseConnection = _confirmClose;
    }

    [TearDown]
    public void CloseWhatAFailedTestLeft()
    {
        foreach (ConnectionTab tab in OpenTabs())
            Close(tab);
        Application.DoEvents();
    }

    [TestCase(10)]
    [TestCase(50)]
    [TestCase(100)]
    [TestCase(250)]
    [TestCase(500)]
    public void ManyVncSessionsAtOnce(int count)
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        OpenAndCloseAtOnce($"{count} VNC sessions at once", server, ProtocolType.VNC, count, secondsPerSession: 1);
    }

    [TestCase(10)]
    [TestCase(50)]
    public void ManyPuttySessionsAtOnce(int count)
    {
        using LoopbackServer server = LoopbackServer.Raw();
        OpenAndCloseAtOnce($"{count} PuTTY sessions at once", server, ProtocolType.RAW, count, secondsPerSession: 3);
        PumpUntil(() => PuttyProcesses() == 0, "every PuTTY has ended");
    }

    private static void OpenAndCloseAtOnce(string scenario, LoopbackServer server, ProtocolType protocol, int count, int secondsPerSession)
    {
        ConnectionInfo[] connections = Enumerable.Range(0, count).Select(i => CreateConnection(protocol, server.Port, $"{protocol} {i}")).ToArray();
        ProcessUsage before = ProcessUsage.Now();

        Time(scenario, "open", 10 + count * secondsPerSession, () =>
        {
            foreach (ConnectionInfo connection in connections)
                Runtime.ConnectionInitiator.OpenConnection(connection);
            PumpUntil(() => server.Sessions == count && connections.All(connection => connection.OpenConnections.Count == 1), "every session is open",
                      10 + count * secondsPerSession);
        });
        Assert.That(OpenTabs(), Has.Length.EqualTo(count));
        ProcessUsage open = ProcessUsage.Now();
        Report(scenario, "GDI objects per session", (open.Gdi - before.Gdi) / (double)count, "", 40);
        Report(scenario, "USER objects per session", (open.User - before.User) / (double)count, "", 40);
        Report(scenario, "threads per session", (open.Threads - before.Threads) / (double)count, "", 4);
        Report(scenario, "private memory per session", (open.PrivateMb - before.PrivateMb) / count, "MB", 20);

        Time(scenario, "close", 10 + count * secondsPerSession, () =>
        {
            foreach (ConnectionTab tab in OpenTabs())
                Close(tab);
            PumpUntil(() => server.Sessions == 0 && connections.All(connection => connection.OpenConnections.Count == 0), "every session is closed",
                      10 + count * secondsPerSession);
        });
        Assert.That(OpenTabs(), Is.Empty);
        Assert.That(Runtime.ConnectionInitiator.ActiveConnections, Is.Empty);
        AssertNoErrorMessages();
    }

    [Test]
    public void ClosedVncSessionsLeaveNothingBehind()
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        ConnectionInfo connection = CreateConnection(ProtocolType.VNC, server.Port, "VNC");
        OpenAndCloseInTurn("100 VNC sessions in turn", 20, 100, () => OpenAndClose(connection, server));
    }

    // Only a number for the report, without a limit: VncSharpCore waits up to 3 seconds in Disconnect for its thread, which
    // waits for the window at the same time. That cannot be changed here, because the library is a package.
    [Test]
    public void ClosingASessionWhileItsScreenChanges()
    {
        const string scenario = "VNC session with a changing screen";
        using LoopbackServer server = LoopbackServer.Vnc(isChanging: true);
        ConnectionInfo connection = CreateConnection(ProtocolType.VNC, server.Port, "VNC");
        double longest = 0;
        for (int i = 0; i < 10; i++)
        {
            ConnectionTab tab = Open(connection, server);
            Stopwatch closing = Stopwatch.StartNew();
            Close(tab);
            longest = Math.Max(longest, closing.Elapsed.TotalSeconds);
            PumpUntil(() => server.Sessions == 0 && connection.OpenConnections.Count == 0, "the session is closed");
        }

        Report(scenario, "longest time in which the program does not react when a tab is closed", longest, "s");
        AssertNoErrorMessages();
    }

    [Test]
    public void ClosedPuttySessionsLeaveNothingBehind()
    {
        using LoopbackServer server = LoopbackServer.Raw();
        ConnectionInfo connection = CreateConnection(ProtocolType.RAW, server.Port, "RAW");
        OpenAndCloseInTurn("30 PuTTY sessions in turn", 5, 30, () => OpenAndClose(connection, server));
        PumpUntil(() => PuttyProcesses() == 0, "every PuTTY has ended");
    }

    [Test]
    public void ClosedPanelsLeaveNothingBehind()
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        int number = 0;
        OpenAndCloseInTurn("50 panels with a session in turn", 10, 50, () => OpenAndClosePanel(server, $"Panel {number++}"));
    }

    private static void OpenAndCloseInTurn(string scenario, int warmUp, int count, Func<WeakReference[]> openAndClose)
    {
        for (int i = 0; i < warmUp; i++)
            openAndClose();
        ProcessUsage before = ProcessUsage.Now();
        List<WeakReference[]> closed = [];
        Time(scenario, "open and close", 30 + count * 3, () =>
        {
            for (int i = 0; i < count; i++)
                closed.Add(openAndClose());
        });
        ProcessUsage after = ProcessUsage.Now();

        // First all numbers for the report, then the limits.
        Report(scenario, "more managed memory", after.ManagedMb - before.ManagedMb, "MB");
        Report(scenario, "more private memory", after.PrivateMb - before.PrivateMb, "MB");
        int[] alive = Enumerable.Range(0, closed[0].Length).Select(kind => closed.Count(objects => objects[kind].IsAlive)).ToArray();
        TestContext.Out.WriteLine($"{scenario}: {before} -> {after}, alive {string.Join(", ", alive)}");
        Assert.Multiple(() =>
        {
            // A leak keeps all of them. A few are normal: the tab that had the focus last, and what the garbage collector finds
            // later because a thread or a message has just used it.
            for (int kind = 0; kind < alive.Length; kind++)
                Report(scenario, $"{closed[^1][kind].Target?.GetType().Name ?? KindNames[kind]} still in memory", alive[kind], "", 5 + count / 10);
            Report(scenario, "more GDI objects", after.Gdi - before.Gdi, "", count / 4);
            Report(scenario, "more USER objects", after.User - before.User, "", count / 4);
            Report(scenario, "more handles", after.Handles - before.Handles, "", count / 2 + 20);
            Report(scenario, "more threads", after.Threads - before.Threads, "", 10);
            AssertNoErrorMessages();
        });
    }

    private static readonly string[] KindNames = ["Tab", "InterfaceControl", "Protocol", "Panel"];

    // Not inlined, so that no local variable of the test keeps the objects.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] OpenAndClose(ConnectionInfo connection, LoopbackServer server)
    {
        ConnectionTab tab = Open(connection, server);
        InterfaceControl control = (InterfaceControl)tab.Tag;
        WeakReference[] objects = [new(tab), new(control), new(control.Protocol)];
        Close(tab);
        PumpUntil(() => server.Sessions == 0 && connection.OpenConnections.Count == 0, "the session is closed");
        return objects;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] OpenAndClosePanel(LoopbackServer server, string name)
    {
        ConnectionInfo connection = CreateConnection(ProtocolType.VNC, server.Port, "VNC");
        connection.Panel = name;
        ConnectionTab tab = Open(connection, server);
        InterfaceControl control = (InterfaceControl)tab.Tag;
        ConnectionWindow panel = Panels().Single(window => window.TabText == name);
        WeakReference[] objects = [new(tab), new(control), new(control.Protocol), new(panel)];
        panel.Close();
        PumpUntil(() => server.Sessions == 0 && connection.OpenConnections.Count == 0 && panel.IsDisposed, "the panel is closed");
        return objects;
    }

    private static ConnectionTab Open(ConnectionInfo connection, LoopbackServer server)
    {
        Runtime.ConnectionInitiator.OpenConnection(connection);
        PumpUntil(() => server.Sessions == 1 && connection.OpenConnections.Count == 1, "the session is open");
        // Lets the first picture arrive. ClosingASessionWhileItsScreenChanges is about the other case.
        Stopwatch elapsed = Stopwatch.StartNew();
        PumpUntil(() => elapsed.ElapsedMilliseconds > 100, "the session is idle");
        return OpenTabs().Single();
    }

    private static void Close(ConnectionTab tab)
    {
        tab.silentClose = true;
        tab.Close();
    }

    private static ConnectionInfo CreateConnection(ProtocolType protocol, int port, string name)
    {
        ConnectionInfo connection = new() { Name = name, Protocol = protocol, Hostname = "127.0.0.1", Port = port, Panel = "General" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }

    private static ConnectionWindow[] Panels() => FrmMain.Default.pnlDock.Contents.OfType<ConnectionWindow>().ToArray();

    private static ConnectionTab[] OpenTabs() => Panels().SelectMany(panel => panel.GetDocuments()).OfType<ConnectionTab>().ToArray();

    private static int PuttyProcesses()
    {
        Process[] processes = Process.GetProcessesByName("PuTTYNG");
        Array.ForEach(processes, process => process.Dispose());
        return processes.Length;
    }
}
