using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HuherkoRemote.Connection;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.Cmdline;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools;

/// <summary>
/// The arguments of a batch file and of cmd.exe itself. A real batch file writes down what it received. It is in a folder with
/// a space and is also the working directory, where a value that ran a command would leave a file.
/// </summary>
public class ExternalToolBatchFileTests
{
    private const string Marker = "huherko-marker";

    private ArgvProbe _probe;
    private string _batchFile;
    private string _output;

    [OneTimeSetUp]
    public void CreateBatchFile()
    {
        _probe = ArgvProbe.Create();
        _batchFile = Path.Combine(_probe.Folder, "received arguments.cmd");
        _output = Path.Combine(_probe.Folder, "received.txt");
        // "set" prints a value without reading it as a command, and the last line uses one as careless files do.
        File.WriteAllText(_batchFile, string.Join("\r\n",
            "@echo off",
            "chcp 65001 >nul",
            "set \"HRARG1=%~1\"",
            "set \"HRARG2=%~2\"",
            "set \"HRARG3=%~3\"",
            "set \"HRARG4=%~4\"",
            ">received.txt set HRARG",
            "echo %1 >nul") + "\r\n", Encoding.ASCII);
    }

    [OneTimeTearDown]
    public void DeleteBatchFile() => _probe?.Dispose();

    [SetUp]
    public void Reset()
    {
        _probe.Reset();
        File.Delete(_output);
        File.Delete(Path.Combine(_probe.Folder, Marker));
    }

    private static readonly string[] Values =
    [
        "plain", "1234,56789", "pa;ss", "a=b", "two words", " spaces around ", "tab\there", "p&w", "p|w", "p<w>x", "p^w", "p^^w", "(p)",
        "p%PATH%w", "100%", "%", "%%", "!PATH!", "it's", "zażółć 日本", @"C:\folder\", @"C:\my folder\", "/c", "-x"
    ];

    private static readonly string[] HostileValues =
    [
        $"a&echo x>{Marker}", $"a & echo x>{Marker}", $"a|echo x>{Marker}", $"a\"&echo x>{Marker}&\"b", $"a\" & echo x>{Marker} & \"b",
        $"\"&echo x>{Marker}", $"^\"&echo x>{Marker}", $"a^&echo x>{Marker}", $"a,\"&echo x>{Marker}&rem \"", $"%\"&echo x>{Marker}&%"
    ];

    private static IEnumerable<TestCaseData> ValuesInTemplates()
    {
        foreach (string template in new[] { "%PASSWORD% end", "\"%PASSWORD%\" end", "^\"%PASSWORD%^\" end" })
        foreach (string value in Values)
            yield return new TestCaseData(template, value);
    }

    private static IEnumerable<TestCaseData> HostileValuesInTemplates()
    {
        foreach (string template in new[] { "%DESCRIPTION% end", "\"%DESCRIPTION%\" end", "%-DESCRIPTION% end", "\"%-DESCRIPTION%\" end", "\"%!DESCRIPTION%\" end", "x^%DESCRIPTION% end", "x^^%DESCRIPTION% end", "x^^^^^%DESCRIPTION% end", "^^\"%DESCRIPTION%\" end", "^\"%DESCRIPTION%^\" end", "user:%DESCRIPTION%@host end", "\"a b\"%DESCRIPTION% end" })
        foreach (string value in HostileValues)
            yield return new TestCaseData(template, value);
    }

    [TestCaseSource(nameof(ValuesInTemplates))]
    public void ABatchFileReceivesTheValueAsOneUnchangedArgument(string template, string value)
    {
        Assert.That(RunBatchFile(template, new ConnectionInfo { Password = value }), Is.EqualTo(new[] { value, "end" }));
    }

    [TestCaseSource(nameof(ValuesInTemplates))]
    public void ABatchFileRunByCmdReceivesTheValueAsOneUnchangedArgument(string template, string value)
    {
        Run("%COMSPEC%", $"/c \"{_batchFile}\" {template}", new ConnectionInfo { Password = value });

        Assert.That(ReadOutput(), Is.EqualTo(new[] { value, "end" }));
    }

    [TestCase("user:%PASSWORD%@host end")]
    [TestCase("\"user:%PASSWORD%@host\" end")]
    [TestCase("user:\"%PASSWORD%\"@host end")]
    public void AValueWithTextAroundItStaysInOneArgument(string template)
    {
        string[] expected = ["user:a,b & c@host", "end"];
        ConnectionInfo connection = new() { Password = "a,b & c" };

        Assert.That(RunBatchFile(template, connection), Is.EqualTo(expected));

        File.Delete(_output);
        Run("cmd.exe", $"/c call \"{_batchFile}\" {template}", connection);
        Assert.That(ReadOutput(), Is.EqualTo(expected));
    }

    // The way in which cmd /? says that it has to be quoted
    [Test]
    public void QuotationMarksAroundTheWholeCommandAreRemoved()
    {
        Run("cmd", $"/d /c \"\"{_batchFile}\" \"%PASSWORD%\" %USERNAME%\"", new ConnectionInfo { Password = "a,b & c", Username = "x;y" });

        Assert.That(ReadOutput(), Is.EqualTo(new[] { "a,b & c", "x;y" }));
    }

    [Test]
    public void AnElevatedBatchFileReceivesTheSameArguments()
    {
        ExternalTool tool = new() { FileName = Path.GetFileName(_batchFile), Arguments = "\"%PASSWORD%\" %USERNAME%", WorkingDir = _probe.Folder, RunElevated = true };
        using Process process = new();
        SetProperties(tool, process, new ConnectionInfo { Password = "a,b & c", Username = "x;y" });
        Assert.That(process.StartInfo.Verb, Is.EqualTo("runas"));

        // runas cannot be used in a test, so the same command line runs without elevation.
        using Process child = Process.Start(new ProcessStartInfo(process.StartInfo.FileName, process.StartInfo.Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = _probe.Folder
        });
        Assert.That(child!.WaitForExit(15_000), Is.True);

        Assert.That(ReadOutput(), Is.EqualTo(new[] { "a,b & c", "x;y" }));
    }

    [Test]
    public void AMissingElevatedBatchFileIsAnError()
    {
        ExternalTool tool = new() { FileName = Path.Combine(_probe.Folder, "missing.cmd"), RunElevated = true };
        using Process process = new();

        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() => SetProperties(tool, process, new ConnectionInfo()));

        Assert.That(exception.InnerException, Is.TypeOf<System.ComponentModel.Win32Exception>());
    }

    [TestCaseSource(nameof(HostileValuesInTemplates))]
    public void AValueDoesNotRunACommand(string template, string value)
    {
        ConnectionInfo connection = new() { Description = value };

        RunBatchFile(template, connection);
        AssertNoCommandRan();

        Run("cmd.exe", $"/c \"{_batchFile}\" {template}", connection);
        AssertNoCommandRan();

        Run("cmd.exe", $"/c echo {template}", connection);
        AssertNoCommandRan();

        Run("cmd.exe", $"/c {template}", connection);
        AssertNoCommandRan();
    }

    [TestCase("two words")]
    [TestCase("a,b;c=d & e")]
    [TestCase("a\"b")]
    [TestCase("x\" --inserted \"y")]
    [TestCase("back\\\"slash & more")]
    [TestCase(@"C:\my folder\")]
    [TestCase("p%PATH%w")]
    public void AProgramRunByCmdReceivesTheValueAsOneUnchangedArgument(string value)
    {
        Run("cmd.exe", $"/c \"{_probe.Path}\" -h %HOSTNAME% \"%HOSTNAME%\" end", new ConnectionInfo { Hostname = value });

        Assert.That(_probe.ReadArguments(), Is.EqualTo(new[] { "-h", value, value, "end" }));
    }

    [TestCase("%-USERFIELD%", "-a -b", new[] { "-a", "-b" })]
    [TestCase("%!USERFIELD%", "-a -b", new[] { "-a", "-b" })]
    [TestCase("%-USERFIELD%", "-a \"b c\" d&e", new[] { "-a", "b c", "d&e" })]
    public void TheDocumentedOptOutStillGivesSeveralArguments(string template, string value, string[] expected)
    {
        Assert.That(RunBatchFile(template, new ConnectionInfo { UserField = value }), Is.EqualTo(expected));
    }

    [Test]
    public void TheUserFieldCanHoldTheWholeCommand()
    {
        Run("cmd.exe", "%!USERFIELD%", new ConnectionInfo { UserField = $"/c echo x>{Marker}" });
        Assert.That(File.Exists(Path.Combine(_probe.Folder, Marker)), Is.True);
        File.Delete(Path.Combine(_probe.Folder, Marker));

        Run("cmd.exe", "/c %!USERFIELD%", new ConnectionInfo { UserField = $"echo x>{Marker}" });
        Assert.That(File.Exists(Path.Combine(_probe.Folder, Marker)), Is.True);
        File.Delete(Path.Combine(_probe.Folder, Marker));

        Run("cmd.exe", "/c \"%!USERFIELD%\"", new ConnectionInfo { UserField = $"echo x>{Marker}" });
        Assert.That(File.Exists(Path.Combine(_probe.Folder, Marker)), Is.True);
    }

    [Test]
    public void AnEmptyValueInQuotationMarksKeepsItsPlace()
    {
        Assert.That(RunBatchFile("\"%PASSWORD%\" \"%DESCRIPTION%\" end", new ConnectionInfo { Password = "p", Description = "" }), Is.EqualTo(new[] { "p", "end" }));
        Assert.That(ReadOutput(keepNames: true), Is.EqualTo(new[] { "HRARG1=p", "HRARG3=end" }));
    }

    // The secret is not in the test name, and must not be in the message.
    [TestCase("%PASSWORD%", "secret\r\nsecond line", true)]
    [TestCase("\"%PASSWORD%\"", "secret\nsecond line", true)]
    [TestCase("%PASSWORD% /c echo", "secret", false)]
    public void AValueThatCmdCannotTakeIsRefused(string template, string value, bool isBatchFile)
    {
        ExternalTool tool = new() { FileName = isBatchFile ? _batchFile : "cmd.exe", Arguments = template };
        using Process process = new();

        TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() => SetProperties(tool, process, new ConnectionInfo { Password = value }));

        Assert.That(exception.InnerException, Is.TypeOf<ArgumentException>());
        Assert.That(exception.InnerException.ToString(), Does.Not.Contain("secret"));
    }

    [TestCase("a.cmd", true, false)]
    [TestCase("\"C:\\my tools\\A.BAT\"", true, false)]
    [TestCase("a.bat. ", true, false)]
    [TestCase("cmd", false, true)]
    [TestCase(@"C:\Windows\System32\CMD.EXE", false, true)]
    [TestCase("a.cmd.exe", false, false)]
    [TestCase("mycmd.exe", false, false)]
    [TestCase("powershell", false, false)]
    public void OnlyCmdAndBatchFilesGetTheirOwnRules(string fileName, bool isBatchFile, bool isCmd)
    {
        Assert.That(CmdCommandLine.IsBatchFile(fileName), Is.EqualTo(isBatchFile));
        Assert.That(CmdCommandLine.IsCmd(fileName), Is.EqualTo(isCmd));
    }

    private string[] RunBatchFile(string arguments, ConnectionInfo connection)
    {
        Run(_batchFile, arguments, connection);
        return ReadOutput();
    }

    private void Run(string fileName, string arguments, ConnectionInfo connection)
    {
        ExternalTool tool = new() { FileName = fileName, Arguments = arguments, WorkingDir = _probe.Folder };
        using Process process = new();
        SetProperties(tool, process, connection);
        process.StartInfo.CreateNoWindow = true;
        // For a command that waits for input
        process.StartInfo.RedirectStandardInput = true;
        process.Start();
        process.StandardInput.Close();
        Assert.That(process.WaitForExit(15_000), Is.True);
    }

    private string[] ReadOutput(bool keepNames = false)
    {
        return File.ReadAllLines(_output, Encoding.UTF8)
                   .Where(line => line.StartsWith("HRARG", StringComparison.Ordinal))
                   .Select(line => keepNames ? line : line[(line.IndexOf('=') + 1)..])
                   .ToArray();
    }

    private void AssertNoCommandRan()
    {
        Assert.That(Directory.GetFiles(_probe.Folder).Select(Path.GetFileName).Where(name => name!.StartsWith(Marker, StringComparison.Ordinal)), Is.Empty);
    }

    private static void SetProperties(ExternalTool tool, Process process, ConnectionInfo connection)
    {
        MethodInfo method = typeof(ExternalTool).GetMethod("SetProcessProperties", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(method, Is.Not.Null, "ExternalTool.SetProcessProperties was not found");
        method.Invoke(tool, new object[] { process, connection });
    }
}
