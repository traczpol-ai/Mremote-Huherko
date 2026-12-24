using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using HuherkoRemote.Connection.Protocol.PowerShell;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

// The hostname, username and password of a PowerShell connection come from the connections file. They used to be
// put into the code which follows -Command, so a quote in one of them could run further PowerShell code.
[TestFixture]
[SupportedOSPlatform("windows")]
public class ProtocolPowerShellTests
{
    private const string WindowsPowerShell = "powershell.exe";
    private const string PowerShell7 = "pwsh.exe";

    // Functions come before cmdlets, so the script calls these in place of the ones which would ask for
    // credentials and open a session. They only report what they have received.
    private const string StandIns = @"
function Write-Value($name, $value) {
    [Console]::WriteLine('HUHERKO:' + $name + ':' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$value)))
}
function Get-Credential {
    [CmdletBinding()] param($Message, $UserName)
    Write-Value 'PROMPT' $Message
}
function Enter-PSSession {
    [CmdletBinding()] param($ComputerName, $Credential)
    Write-Value 'COMPUTER' $ComputerName
    Write-Value 'USER' $Credential.UserName
    Write-Value 'PASSWORD' (New-Object System.Net.NetworkCredential('', $Credential.Password)).Password
    [Console]::WriteLine('HUHERKO:VARIABLES-LEFT:' + @(Get-ChildItem Env:HUHERKO_PS_*).Count)
    exit 0
}
";

    private static readonly string[] Variables =
    [
        ProtocolPowerShell.HostnameVariable,
        ProtocolPowerShell.UsernameVariable,
        ProtocolPowerShell.PasswordVariable
    ];

    [TestCase("")]
    [TestCase("localhost")]
    [TestCase("  LocalHost ")]
    public void ALocalConnectionOnlyOpensAShell(string hostname)
    {
        ProcessStartInfo startInfo = ProtocolPowerShell.BuildStartInfo(PowerShell7, hostname, "user", "password");

        Assert.That(startInfo.ArgumentList, Is.EqualTo(new[] { "-NoExit" }));
        foreach (string variable in Variables)
            Assert.That(startInfo.Environment.ContainsKey(variable), Is.False, variable);
    }

    [Test]
    public void TheCommandLineDoesNotDependOnTheValues()
    {
        ProcessStartInfo plain = ProtocolPowerShell.BuildStartInfo(PowerShell7, "server", "user", "password");
        ProcessStartInfo hostile = ProtocolPowerShell.BuildStartInfo(PowerShell7, "a'; exit; '", "\"b\"", "$(exit)");

        Assert.That(hostile.ArgumentList, Is.EqualTo(plain.ArgumentList));
        Assert.That(hostile.Arguments, Is.Empty);
        Assert.That(Variables.Select(variable => hostile.Environment[variable]),
                    Is.EqualTo(new[] { "a'; exit; '", "\"b\"", "$(exit)" }));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void ANulCharacterIsRejected(int field)
    {
        string[] values = ["server", "user", "password"];
        values[field] += "\0NAME=value";

        Assert.That(() => ProtocolPowerShell.BuildStartInfo(PowerShell7, values[0], values[1], values[2]),
                    Throws.ArgumentException);
    }

    private static IEnumerable<TestCaseData> Values()
    {
        foreach (string shell in new[] { WindowsPowerShell, PowerShell7 })
        {
            yield return new TestCaseData(shell,
                    "a'; [Console]::WriteLine('INJECTED'); '",
                    "b\"; [Console]::WriteLine('INJECTED'); \"",
                    "c’; [Console]::WriteLine('INJECTED'); ‘")
                .SetArgDisplayNames(shell, "quotes");
            yield return new TestCaseData(shell,
                    "$([Console]::WriteLine('INJECTED'))",
                    "domain\\-LoginAttempts",
                    " p $env:TEMP `n & | ; %PATH% # żółć \\")
                .SetArgDisplayNames(shell, "expressions");
            yield return new TestCaseData(shell, "server", "user", "")
                .SetArgDisplayNames(shell, "empty password");
        }
    }

    [TestCaseSource(nameof(Values))]
    public void TheScriptReceivesTheValuesAsTheyAre(string shell, string hostname, string username, string password)
    {
        List<string> reported = RunScript(shell, hostname, username, password);

        Assert.That(reported, Is.EqualTo(new[]
        {
            Reported("COMPUTER", hostname),
            Reported("USER", username),
            Reported("PASSWORD", password),
            "HUHERKO:VARIABLES-LEFT:0"
        }));
    }

    [TestCase(WindowsPowerShell)]
    [TestCase(PowerShell7)]
    public void WithoutAUsernameTheScriptAsksForCredentials(string shell)
    {
        List<string> reported = RunScript(shell, "server", "", "");

        Assert.That(reported, Is.EqualTo(new[] { Reported("PROMPT", "server") }));
    }

    private const string ProgramFiles = @"C:\Program Files";
    private const string LocalData = @"C:\Users\someone\AppData\Local";
    private const string System32 = @"C:\Windows\System32";
    private const string InstalledForAll = ProgramFiles + @"\PowerShell\7\pwsh.exe";
    private const string InstalledForUser = LocalData + @"\Microsoft\WindowsApps\pwsh.exe";
    private const string ComesWithWindows = System32 + @"\WindowsPowerShell\v1.0\powershell.exe";

    [Test]
    public void PowerShell7ForAllUsersComesFirst()
    {
        Assert.That(Find(InstalledForAll, InstalledForUser, ComesWithWindows), Is.EqualTo(InstalledForAll));
    }

    [Test]
    public void PowerShell7OfTheCurrentUserIsUsedNext()
    {
        Assert.That(Find(InstalledForUser, ComesWithWindows), Is.EqualTo(InstalledForUser));
    }

    [Test]
    public void WithoutPowerShell7WindowsPowerShellIsUsed()
    {
        Assert.That(Find(ComesWithWindows), Is.EqualTo(ComesWithWindows));
    }

    [Test]
    public void NothingIsFoundWithoutAnyPowerShell()
    {
        Assert.That(Find(), Is.Null);
    }

    [Test]
    public void AnUnknownFolderIsNotSearched()
    {
        string found = ProtocolPowerShell.FindPowerShell("", null, System32, _ => true);

        Assert.That(found, Is.EqualTo(ComesWithWindows));
    }

    [Test]
    public void APowerShellIsFoundOnThisComputer()
    {
        string found = ProtocolPowerShell.FindPowerShell(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.SystemDirectory,
            File.Exists);

        Assert.That(found, Is.Not.Null);
        Assert.That(File.Exists(found), Is.True);
    }

    private static string Find(params string[] files) =>
        ProtocolPowerShell.FindPowerShell(ProgramFiles, LocalData, System32, path => files.Contains(path));

    private static string Reported(string name, string value) =>
        $"HUHERKO:{name}:{Convert.ToBase64String(Encoding.UTF8.GetBytes(value))}";

    // Runs the command of a connection, with the stand-ins in front of it, and returns what they reported.
    private static List<string> RunScript(string shell, string hostname, string username, string password)
    {
        ProcessStartInfo startInfo = ProtocolPowerShell.BuildStartInfo(FindShell(shell), hostname, username, password);
        startInfo.ArgumentList[2] = StandIns + startInfo.ArgumentList[2];
        startInfo.ArgumentList.Insert(0, "-NonInteractive");
        startInfo.ArgumentList.Insert(0, "-NoProfile");
        // Each PowerShell has to build its module path itself: the one of the test run may belong to the other.
        startInfo.Environment.Remove("PSModulePath");
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        using Process process = Process.Start(startInfo);
        Assert.That(process, Is.Not.Null);
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        process.StandardInput.Close();
        if (!process.WaitForExit(60000))
        {
            process.Kill(true);
            Assert.Fail($"{shell} did not end");
        }

        string text = output.Result + errors.Result;
        TestContext.Out.WriteLine(text);
        Assert.That(text, Does.Not.Contain("INJECTED"));
        return output.Result.Split('\n')
                     .Select(line => line.TrimEnd('\r'))
                     .Where(line => line.StartsWith("HUHERKO:", StringComparison.Ordinal))
                     .ToList();
    }

    private static string FindShell(string shell)
    {
        if (shell == WindowsPowerShell)
            return Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", shell);

        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                        "PowerShell", "7");
        string found = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                       .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                       .Prepend(installed)
                       .Select(folder => Path.Combine(folder.Trim('"'), shell))
                       .FirstOrDefault(File.Exists);
        if (found == null)
            Assert.Ignore("PowerShell 7 is not installed.");
        return found;
    }
}
