using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.WinBox;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

/// <summary>Small programs stand in for WinBox.</summary>
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class WinBoxTests
{
    private const string User = "synthetic user";
    private const string Password = "a \"quoted\" \\ & $ secret\\";

    private const string WindowSource = @"
using System.Windows.Forms;
static class Program
{
    static void Main()
    {
        // As WinBox 3: a window for the login, then another one.
        using (var login = new Form { Text = ""login"" })
        {
            var timer = new Timer { Interval = 1500 };
            timer.Tick += delegate { login.Close(); };
            timer.Start();
            Application.Run(login);
        }
        Application.Run(new Form { Text = ""router"" });
    }
}";

    private SettingsSnapshot _settings;
    private Func<(WinBoxPasswordUse, bool)> _ask;
    private string _folder;

    [SetUp]
    public void SetUp()
    {
        _settings = new SettingsSnapshot();
        _ask = WinBoxProgram.AskAboutPassword;
        _folder = Directory.CreateTempSubdirectory("huherko-winbox-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        WinBoxProgram.AskAboutPassword = _ask;
        _settings.Dispose();
        Directory.Delete(_folder, true);
    }

    [TestCase("router.example", 8291, "router.example")]
    [TestCase(" 192.0.2.1 ", 0, "192.0.2.1")]
    [TestCase("192.0.2.1", 9999, "192.0.2.1:9999")]
    [TestCase("2001:db8::1", 8291, "[2001:db8::1]")]
    [TestCase("[2001:db8::1]", 9999, "[2001:db8::1]:9999")]
    [TestCase("D4:CA:6D:00:00:01", 9999, "D4:CA:6D:00:00:01")]
    [TestCase("--romon", 8291, null)]
    [TestCase("-h", 8291, null)]
    [TestCase("router example", 8291, null)]
    [TestCase("router\" admin", 8291, null)]
    [TestCase("http://router.example", 8291, null)]
    [TestCase("", 8291, null)]
    [TestCase(null, 8291, null)]
    public void OnlyAnAddressIsPassed(string host, int port, string expected) =>
        Assert.That(WinBoxProgram.Address(host, port), Is.EqualTo(expected));

    [Test]
    public void EachValueArrivesAsOneArgument()
    {
        using ArgvProbe probe = ArgvProbe.Create();

        new ProtocolWinBox().Start(probe.Path, "192.0.2.1", User, Password);

        Assert.That(probe.ReadArguments(), Is.EqualTo(new[] { "192.0.2.1", User, Password }));
    }

    [TestCase(User, "")]
    [TestCase("", Password)]
    [TestCase("--force-update", Password)]
    [TestCase(User, "-v")]
    public void WithoutAUsableLoginOnlyTheAddressIsPassed(string username, string password)
    {
        Assert.That(WinBoxProgram.HasLogin(username, password), Is.False);
        Assert.That(WinBoxProgram.Arguments("192.0.2.1", username, password), Is.EqualTo(new[] { "192.0.2.1" }));
    }

    [Test]
    public void ThePasswordIsOnlyPassedIfTheUserAgrees()
    {
        int questions = 0;
        (WinBoxPasswordUse, bool) answer = (WinBoxPasswordUse.Ask, false);
        WinBoxProgram.AskAboutPassword = () =>
        {
            questions++;
            return answer;
        };
        Assert.That(new OptionsAdvancedPage().WinBoxPasswordUse, Is.EqualTo((int)WinBoxPasswordUse.Ask));
        OptionsAdvancedPage.Default.WinBoxPasswordUse = (int)WinBoxPasswordUse.Ask;

        Assert.That(WinBoxProgram.AllowPassword(), Is.False, "the window was closed");
        answer = (WinBoxPasswordUse.CommandLine, false);
        Assert.That(WinBoxProgram.AllowPassword(), Is.True);
        answer = (WinBoxPasswordUse.TypeInWinBox, false);
        Assert.That(WinBoxProgram.AllowPassword(), Is.False);
        Assert.That(questions, Is.EqualTo(3));

        answer = (WinBoxPasswordUse.CommandLine, true);
        Assert.That(WinBoxProgram.AllowPassword(), Is.True);
        Assert.That(WinBoxProgram.AllowPassword(), Is.True);
        Assert.That(questions, Is.EqualTo(4), "asked again");

        OptionsAdvancedPage.Default.WinBoxPasswordUse = (int)WinBoxPasswordUse.TypeInWinBox;
        Assert.That(WinBoxProgram.AllowPassword(), Is.False);
        Assert.That(questions, Is.EqualTo(4));
    }

    [Test]
    public void OnlyAProgramThatIsThereIsStarted()
    {
        Assert.That(new OptionsAdvancedPage().WinBoxPath, Is.Empty);
        string program = Path.Combine(_folder, "winbox64.exe");
        OptionsAdvancedPage.Default.WinBoxPath = program;
        Assert.That(WinBoxProgram.FindProgram(), Is.Null, "missing");

        File.WriteAllText(program, "");
        Assert.That(WinBoxProgram.FindProgram(), Is.EqualTo(program));

        foreach (string path in new[] { "", "winbox64.exe", @"..\winbox64.exe", Path.ChangeExtension(program, ".cmd") })
        {
            if (path.EndsWith(".cmd")) File.WriteAllText(path, "");
            OptionsAdvancedPage.Default.WinBoxPath = path;
            Assert.That(WinBoxProgram.FindProgram(), Is.Null, path);
        }
    }

    [Test]
    public void AConnectionIsSavedWithItsProtocolAndHasThePortOfWinBox()
    {
        string file = Path.Combine(_folder, "confCons.xml");
        ConnectionInfo router = new() { Name = "router", Protocol = ProtocolType.WinBox };
        router.SetDefaultPort();
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(router);
        ConnectionTreeModel connections = new();
        connections.AddRootNode(root);
        new XmlConnectionsSaver(file, new SaveFilter()).Save(connections);

        ConnectionInfo loaded = new XmlConnectionsDeserializer().Deserialize(File.ReadAllText(file), true).GetRecursiveChildList().Single();

        Assert.That((loaded.Protocol, loaded.Port), Is.EqualTo((ProtocolType.WinBox, 8291)));
        Assert.That(new ProtocolFactory().CreateProtocol(loaded), Is.TypeOf<ProtocolWinBox>());
    }

    [Test]
    public void TheWindowIsInTheTabAndEndsWithIt()
    {
        using ArgvProbe program = ArgvProbe.Create(WindowSource);
        OptionsAdvancedPage.Default.WinBoxPath = program.Path;
        ConnectionInfo info = new() { Hostname = "192.0.2.1", Protocol = ProtocolType.WinBox };
        using Form form = new() { Width = 500, Height = 400 };
        ProtocolWinBox protocol = new();
        protocol.InterfaceControl = new InterfaceControl(form, protocol, info);
        form.Show();

        Assert.That(protocol.Connect(), Is.True);
        using Process process = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(program.Path)).Single();
        try
        {
            IntPtr host = protocol.InterfaceControl.Handle;
            Assert.That(Wait(() => TitleIn(host) == "login"), Is.True, "no login window in the tab");
            Assert.That(Wait(() => TitleIn(host) == "router"), Is.True, "no second window in the tab");

            protocol.Close();

            Assert.That(process.WaitForExit(10_000), Is.True, "still running");
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }

    private static string TitleIn(IntPtr host)
    {
        System.Text.StringBuilder title = new(100);
        IntPtr window = HuherkoRemote.App.NativeMethods.FindWindowEx(host, IntPtr.Zero, null, null);
        if (window != IntPtr.Zero) _ = HuherkoRemote.App.NativeMethods.GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }

    private static bool Wait(Func<bool> condition)
    {
        Stopwatch time = Stopwatch.StartNew();
        while (time.Elapsed < TimeSpan.FromSeconds(20))
        {
            Application.DoEvents();
            if (condition()) return true;
            Thread.Sleep(20);
        }

        return false;
    }
}
