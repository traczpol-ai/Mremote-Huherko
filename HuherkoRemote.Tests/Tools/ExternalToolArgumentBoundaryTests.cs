using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.CustomCollections;
using HuherkoRemote.UI.Window;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Tests.Tools;

/// <summary>
/// Connection values (they may come from an imported file) must not change the arguments of an
/// external tool. The child process is a probe that records what it really received.
/// </summary>
public class ExternalToolArgumentBoundaryTests
{
    private const string Secret = "pr06-synthetic-secret";
    private ArgvProbe _probe;

    [OneTimeSetUp]
    public void CreateProbe() => _probe = ArgvProbe.Create();

    [OneTimeTearDown]
    public void DeleteProbe() => _probe?.Dispose();

    [SetUp]
    public void Reset() => _probe.Reset();

    private static IEnumerable<string> HostileValues()
    {
        yield return "two words";
        yield return "host --inserted yes";
        yield return "x\" --inserted \"y";
        yield return "a\"b";
        yield return "it's here";
        yield return @"C:\folder name\";
        yield return @"back\\slash\";
        yield return "zażółć gęślą 日本";
        yield return "line1\r\nline2";
        yield return "a;b & c | d (e) %f% !g! <h> ^i";
        yield return " surrounded ";
        yield return "tab\there";
        yield return new string('a', 2000) + " " + new string('b', 2000);
    }

    [TestCaseSource(nameof(HostileValues))]
    public void ValueStaysInOneArgument(string value)
    {
        ConnectionInfo connection = new() { Hostname = value };
        // The escaping of the value itself is the unchanged behaviour of the parser.
        string expected = new ExternalToolArgumentParser(connection).ParseArguments("%HOSTNAME%");

        string[] received = Run("-h %HOSTNAME% -x end", connection);

        Assert.That(received, Is.EqualTo(new[] { "-h", expected, "-x", "end" }));
    }

    [Test]
    public void OrdinaryValuesArriveAsBefore()
    {
        ConnectionInfo connection = new() { Hostname = "host.example", Username = "admin", Password = "Z-3=Wv99/Aq" };

        string[] received = Run("-u %USERNAME% -p %PASSWORD% scp://%USERNAME%@%HOSTNAME%/ \"%HOSTNAME%\" \"fixed text\"", connection);

        Assert.That(received, Is.EqualTo(new[] { "-u", "admin", "-p", "Z-3=Wv99/Aq", "scp://admin@host.example/", "host.example", "fixed text" }));
    }

    [Test]
    public void EmptyValueAddsNoArgument()
    {
        Assert.That(Run("-p %DESCRIPTION% end", new ConnectionInfo { Description = "" }), Is.EqualTo(new[] { "-p", "end" }));
    }

    [TestCase("%-USERFIELD%")]
    [TestCase("%!USERFIELD%")]
    public void DocumentedOptOutStillSplitsIntoArguments(string variable)
    {
        string[] received = Run(variable, new ConnectionInfo { UserField = "-a -b" });

        Assert.That(received, Is.EqualTo(new[] { "-a", "-b" }));
    }

    [Test]
    public void EnvironmentVariableStillSplitsIntoArguments()
    {
        Environment.SetEnvironmentVariable("HUHERKO_PR06_FLAGS", "-a -b");
        try
        {
            Assert.That(Run("%HUHERKO_PR06_FLAGS%", new ConnectionInfo()), Is.EqualTo(new[] { "-a", "-b" }));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HUHERKO_PR06_FLAGS", null);
        }
    }

    // Elevated and integrated tools get one command line. runas cannot be used in a test, so the
    // same command line is given to the probe without elevation.
    [TestCase("-h %HOSTNAME% end", "plain", "plain")]
    [TestCase("-h \"%HOSTNAME%\" end", "two words", "two words")]
    [TestCase("-h %HOSTNAME% end", @"C:\folder\", @"C:\folder\")]
    public void CommandLineForElevatedToolKeepsAllowedValues(string template, string value, string expected)
    {
        Process process = Prepare(template, new ConnectionInfo { Hostname = value }, elevated: true);
        using Process child = Process.Start(new ProcessStartInfo(_probe.Path, process.StartInfo.Arguments) { UseShellExecute = false });
        Assert.That(child!.WaitForExit(15_000), Is.True);

        Assert.That(_probe.ReadArguments(), Is.EqualTo(new[] { "-h", expected, "end" }));
    }

    // The secret is added inside the test so that it does not appear in test names and results.
    [TestCase("-p %PASSWORD% end", " --inserted")]
    [TestCase("-p %PASSWORD% end", "\t--inserted")]
    [TestCase("-p \"%PASSWORD%\" end", "\" --inserted \"")]
    [TestCase("-p \"%PASSWORD%\" end", "\\")]
    public void CommandLineForElevatedToolRefusesValuesThatChangeArguments(string template, string suffix)
    {
        string value = Secret + suffix;
        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(
            () => Prepare(template, new ConnectionInfo { Password = value }, elevated: true));

        Assert.That(exception.InnerException, Is.TypeOf<ArgumentException>());
        Assert.That(exception.InnerException.ToString(), Does.Not.Contain(Secret));
    }

    [Test]
    public void IntegratedToolIsNotStartedWithAnInsertedArgument()
    {
        ExternalTool tool = new()
        {
            DisplayName = "pr06 probe",
            FileName = _probe.Path,
            Arguments = "-h %HOSTNAME%",
            TryIntegrate = true
        };
        var previous = Runtime.ExternalToolsService.ExternalTools;
        Runtime.ExternalToolsService.ExternalTools = new FullyObservableCollection<ExternalTool> { tool };
        try
        {
            IntegratedProgram protocol = new();
            ConnectionInfo connection = new() { ExtApp = tool.DisplayName, Protocol = ProtocolType.IntApp, Hostname = "host --inserted" };
            protocol.InterfaceControl = new InterfaceControl(new ConnectionWindow(new DockContent()), protocol, connection);
            protocol.Initialize();

            bool connected = protocol.Connect();

            Assert.That(_probe.WasStarted(3_000), Is.False);
            Assert.That(connected, Is.False);
        }
        finally
        {
            Runtime.ExternalToolsService.ExternalTools = previous;
        }
    }

    [TestCase("a&echo.>pr06marker")]
    [TestCase("a & echo x>pr06marker")]
    [TestCase("a\" & echo x>pr06marker & \"")]
    [TestCase("a|echo x>pr06marker")]
    public void ValueDoesNotRunASecondCommandThroughCmd(string value)
    {
        ExternalTool tool = new() { FileName = "%COMSPEC%", Arguments = "/c echo %HOSTNAME%", WorkingDir = _probe.Folder };
        string marker = Path.Combine(_probe.Folder, "pr06marker");
        File.Delete(marker);
        using Process process = new();
        SetProperties(tool, process, new ConnectionInfo { Hostname = value });
        process.StartInfo.CreateNoWindow = true;

        process.Start();

        Assert.That(process.WaitForExit(15_000), Is.True);
        Assert.That(File.Exists(marker), Is.False);
    }

    [Test]
    public void ExitCodeAndWorkingDirectoryAreUnchanged()
    {
        ExternalTool tool = new() { FileName = "%COMSPEC%", Arguments = "/c exit %PORT%", WorkingDir = _probe.Folder };
        using Process process = new();
        SetProperties(tool, process, new ConnectionInfo { Port = 7 });
        process.StartInfo.CreateNoWindow = true;

        process.Start();

        Assert.That(process.WaitForExit(15_000), Is.True);
        Assert.That(process.ExitCode, Is.EqualTo(7));
        Assert.That(process.StartInfo.WorkingDirectory, Is.EqualTo(_probe.Folder));
    }

    [Test]
    public void MissingProgramIsReportedWithoutTheSecret()
    {
        ExternalTool tool = new()
        {
            FileName = Path.Combine(_probe.Folder, "missing tool.exe"),
            Arguments = "-p %PASSWORD%"
        };
        int before = Runtime.MessageCollector.Messages.Count();

        tool.Start(new ConnectionInfo { Password = Secret });

        string[] added = Runtime.MessageCollector.Messages.Skip(before).Select(message => message.Text).ToArray();
        Assert.That(added, Is.Not.Empty);
        Assert.That(string.Join("\n", added), Does.Not.Contain(Secret));
    }

    private string[] Run(string arguments, ConnectionInfo connection)
    {
        using Process process = Prepare(arguments, connection, elevated: false);
        process.Start();
        Assert.That(process.WaitForExit(15_000), Is.True);
        return _probe.ReadArguments();
    }

    private Process Prepare(string arguments, ConnectionInfo connection, bool elevated)
    {
        ExternalTool tool = new() { FileName = _probe.Path, Arguments = arguments, RunElevated = elevated };
        Process process = new();
        SetProperties(tool, process, connection);
        return process;
    }

    private static void SetProperties(ExternalTool tool, Process process, ConnectionInfo connection)
    {
        MethodInfo method = typeof(ExternalTool).GetMethod("SetProcessProperties", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(method, Is.Not.Null, "ExternalTool.SetProcessProperties was not found");
        method.Invoke(tool, new object[] { process, connection });
    }
}
