using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using ExternalConnectors;
using ExternalConnectors.OP;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

// Some tests change the current directory and PATH of the process.
[NonParallelizable]
public class OnePasswordCliTests
{
    private const string NotAReference = "not a reference";

    private string _folder;

    [SetUp]
    public void Setup() => _folder = Directory.CreateTempSubdirectory("huherko op ").FullName;

    [TearDown]
    public void Teardown() => Directory.Delete(_folder, true);

    [Test]
    public void AnOpInTheCurrentDirectoryIsNotStarted()
    {
        string currentDirectory = Environment.CurrentDirectory;
        string path = Environment.GetEnvironmentVariable("PATH");
        // It would end with an error that says something else.
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(_folder, "op.exe"));
        try
        {
            Environment.CurrentDirectory = _folder;
            Environment.SetEnvironmentVariable("PATH", Environment.SystemDirectory);

            Assert.That(() => OnePasswordCli.ReadPassword("op://vault/item", out _, out _, out _, out _),
                Throws.TypeOf<OnePasswordCliException>().With.Message.StartsWith("op.exe was not found"));
        }
        finally
        {
            Environment.CurrentDirectory = currentDirectory;
            Environment.SetEnvironmentVariable("PATH", path);
        }
    }

    [Test]
    public void TheFolderOfTheProgramComesBeforeThePath()
    {
        string program = CreateOp("program"), first = CreateOp("first"), second = CreateOp("second");
        string empty = Directory.CreateDirectory(Path.Combine(_folder, "empty")).FullName;

        Assert.Multiple(() =>
        {
            Assert.That(OnePasswordCli.FindExecutable(program, first), Is.EqualTo(Path.Combine(program, "op.exe")));
            Assert.That(OnePasswordCli.FindExecutable(empty, $"{empty};{first};{second}"), Is.EqualTo(Path.Combine(first, "op.exe")));
            Assert.That(OnePasswordCli.FindExecutable(empty, $" \"{second}\" "), Is.EqualTo(Path.Combine(second, "op.exe")));
            Assert.That(OnePasswordCli.FindExecutable(empty, empty), Is.Null);
            Assert.That(OnePasswordCli.FindExecutable(empty, null), Is.Null);
        });
    }

    [Test]
    public void AFolderWithoutAFullPathDoesNotCount()
    {
        string currentDirectory = Environment.CurrentDirectory;
        string folder = CreateOp("relative");
        try
        {
            Environment.CurrentDirectory = _folder;

            Assert.That(OnePasswordCli.FindExecutable("", $";.;relative;.\\relative;{folder[..2]}relative;{folder[2..]}"), Is.Null);
        }
        finally
        {
            Environment.CurrentDirectory = currentDirectory;
        }
    }

    private string CreateOp(string name)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_folder, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "op.exe"), "");
        return folder;
    }

    [Test]
    public void StandardErrorIsReadWhileTheCommandRuns()
    {
        // 5000 lines on stderr fill its pipe long before the command ends. Reading stdout to the end first
        // waits for an end that never comes, so the read runs on another thread and the test has a limit.
        Task<(int ExitCode, string Output, string Error)> run = Task.Run(() =>
        {
            int exitCode = OnePasswordCli.RunCommand("cmd.exe",
                ["/c", "for /l %i in (1,1,5000) do @echo 0123456789012345678901234567890123456789 1>&2"],
                out string output, out string error);
            return (exitCode, output, error);
        });

        Assert.That(run.Wait(TimeSpan.FromSeconds(60)), Is.True, "RunCommand did not return");
        Assert.Multiple(() =>
        {
            Assert.That(run.Result.ExitCode, Is.Zero);
            Assert.That(run.Result.Output, Is.Empty);
            Assert.That(run.Result.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries), Has.Length.EqualTo(5000));
        });
    }

    [Test]
    public void CommandThatDoesNotFinishIsStopped()
    {
        Stopwatch stopwatch = Stopwatch.StartNew();

        OnePasswordCliException ex = Assert.Throws<OnePasswordCliException>(() =>
            OnePasswordCli.RunCommand("cmd.exe", ["/c", "ping -n 30 127.0.0.1"], out _, out _, timeoutMilliseconds: 1000));

        Assert.Multiple(() =>
        {
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)));
            Assert.That(ex.Arguments, Is.EqualTo("cmd.exe /c ping -n 30 127.0.0.1"));
        });
    }

    [Test]
    public async Task ReadAheadThrowsWhatTheReadThrows()
    {
        OnePasswordRead readAhead = await OnePasswordCli.ReadPasswordAsync(NotAReference);
        string username = "from the connection", password = "from the connection", domain = "from the connection";
        VaultPrivateKey privateKey = null;

        Assert.Throws<UriFormatException>(() => OnePasswordCli.ReadPassword(NotAReference, out _, out _, out _, out _));
        Assert.Throws<UriFormatException>(() =>
            OnePasswordCli.ReadPassword(readAhead, NotAReference, ref username, ref password, ref domain, ref privateKey));
        Assert.Multiple(() =>
        {
            Assert.That(username, Is.EqualTo("from the connection"));
            Assert.That(password, Is.EqualTo("from the connection"));
            Assert.That(domain, Is.EqualTo("from the connection"));
            Assert.That(privateKey, Is.Null);
        });
    }

    [Test]
    public async Task ReadAheadIsUsedEvenIfTheReferenceChanged()
    {
        OnePasswordRead readAhead = await OnePasswordCli.ReadPasswordAsync(NotAReference);
        string username = "", password = "", domain = "";
        VaultPrivateKey privateKey = null;

        // The read ahead throws UriFormatException; reading null would throw ArgumentNullException.
        Assert.Throws<UriFormatException>(() =>
            OnePasswordCli.ReadPassword(readAhead, null, ref username, ref password, ref domain, ref privateKey));
    }

    [Test]
    public void WithoutAReadAheadTheReferenceIsRead()
    {
        string username = "", password = "", domain = "";
        VaultPrivateKey privateKey = null;

        Assert.Throws<ArgumentNullException>(() =>
            OnePasswordCli.ReadPassword(null, null, ref username, ref password, ref domain, ref privateKey));
    }
}
