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
public class SessionLoadTests : LoadTest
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
            PumpUntil(() => server.Sessions == count && connections.All(connection => connection.OpenConnections.Count == 1), "every session is open");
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
            PumpUntil(() => server.Sessions == 0 && connections.All(connection => connection.OpenConnections.Count == 0), "every session is closed");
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

    [Test]
    public void ATemporaryPanelDiagnosis()
    {
        using LoopbackServer server = LoopbackServer.Vnc();
        for (int i = 0; i < 3; i++) OpenAndClosePanel(server, $"Warm {i}");
        ProcessUsage.Now();
        var before = Windows().GroupBy(c => c.GetType().FullName).ToDictionary(g => g.Key, g => g.Count());
        for (int i = 0; i < 5; i++) OpenAndClosePanel(server, $"Diag {i}");
        ProcessUsage.Now();
        Control[] now = Windows();
        foreach (var g in now.GroupBy(c => c.GetType().FullName))
            if (g.Count() != before.GetValueOrDefault(g.Key))
                TestContext.Out.WriteLine($"DIAG windows {g.Key}: {before.GetValueOrDefault(g.Key)} -> {g.Count()}, parents {string.Join(",", g.Select(c => c.Parent?.GetType().Name ?? "none").Distinct())}, disposed {g.Count(c => c.IsDisposed)}, items {string.Join(";", g.OfType<ToolStrip>().Select(s => s.Items.Count + ":" + (s.Items.Count > 0 ? s.Items[0].Text : "") + ":" + s.Name + ":" + s.GetType().Name))}");
        var seen = new Dictionary<object, (object From, string Field)>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<object>();
        void Add(object o, object from, string field)
        {
            if (o == null || o is string || o is Type || o is System.Reflection.MemberInfo || o is WeakReference || o is Array { Length: > 0 } a && a.GetType().GetElementType()!.IsPrimitive) return;
            if (o.GetType().IsPrimitive || o.GetType().IsPointer || !seen.TryAdd(o, (from, field))) return;
            queue.Enqueue(o);
        }
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Where(x => x.GetName().Name is string n && (n.StartsWith("HuherkoRemote") || n.StartsWith("WeifenLuo") || n.StartsWith("System.Windows.Forms") || n.StartsWith("VncSharp") || n == "Microsoft.Win32.SystemEvents")))
        {
            Type[] types; try { types = assembly.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (Type t in types.Where(t => !t.ContainsGenericParameters))
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                    if (!f.IsLiteral && !f.FieldType.IsPointer && !f.FieldType.IsByRefLike) try { Add(f.GetValue(null), null, "static " + t.FullName + "." + f.Name); } catch (Exception) { TestContext.Out.Write(""); }
        }
        int statics = queue.Count;
        void Search(string roots)
        {
            var found = new Dictionary<string, int>();
            while (queue.Count > 0 && seen.Count < 4_000_000)
            {
                object o = queue.Dequeue();
                if (o is ConnectionWindow { IsDisposed: true } or DockPane { IsDisposed: true })
                {
                    var path = new List<string>(); object x = o;
                    while (x != null) { var (from, field) = seen[x]; path.Add($"{x.GetType().Name} <- {field}"); x = from; }
                    string text = string.Join(" | ", path); found[text] = found.GetValueOrDefault(text) + 1; continue;
                }
                if (o is Array array) { if (array.Rank == 1) foreach (object item in array) Add(item, o, "[]"); continue; }
                for (Type t = o.GetType(); t != null; t = t.BaseType)
                    foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                        if (!f.FieldType.IsPrimitive && !f.FieldType.IsPointer && !f.FieldType.IsByRefLike) Add(f.GetValue(o), o, f.Name);
            }
            foreach (var p in found.OrderByDescending(p => p.Value).Take(12)) TestContext.Out.WriteLine($"DIAG {roots} x{p.Value}: {p.Key}");
            TestContext.Out.WriteLine($"DIAG {roots}: {found.Values.Sum()} found, {seen.Count} objects");
        }
        Search("statics");
        foreach (Control c in now) Add(c, null, "window " + c.GetType().Name + " parent " + c.Parent?.GetType().Name);
        Search("windows");
    }

    private static Control[] Windows()
    {
        List<IntPtr> handles = [];
        EnumThreadWindows(GetCurrentThreadId(), (h, _) => { handles.Add(h); EnumChildWindows(h, (k, _) => { handles.Add(k); return true; }, 0); return true; }, 0);
        for (IntPtr h = FindWindowEx(-3, 0, null, null); h != 0; h = FindWindowEx(-3, h, null, null)) { handles.Add(h); EnumChildWindows(h, (k, _) => { handles.Add(k); return true; }, 0); }
        return handles.Select(Control.FromHandle).Where(c => c != null).Distinct().ToArray();
    }
    private delegate bool EnumProc(IntPtr h, IntPtr p);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint t, EnumProc p, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string w);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
