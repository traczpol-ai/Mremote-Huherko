using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.App.Logging;
using NLog;
using NLog.Config;
using NUnit.Framework;
using Logger = HuherkoRemote.App.Logger;
using Options = HuherkoRemote.Properties.OptionsNotificationsPage;

namespace HuherkoRemote.Tests.App;

/// <summary>The expected values were taken from the log and the syslog packets that log4net 3.6.0 wrote with the same configuration.</summary>
[NonParallelizable]
public class LoggerTests
{
    private const int MaxFileSize = 10 * 1024 * 1024;
    private const string Time = @"\d{4}-\d\d-\d\d \d\d:\d\d:\d\d,\d{3}";

    private string _folder;
    private string _log;
    private bool _logToSyslog;
    private string _syslogHost;
    private int _syslogPort;

    [SetUp]
    public void Setup()
    {
        _folder = Path.Combine(Path.GetTempPath(), "HuherkoRemote.LoggerTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _log = Path.Combine(_folder, "Huherko Remote.log");
        _logToSyslog = Options.Default.LogToSyslog;
        _syslogHost = Options.Default.SyslogServerHost;
        _syslogPort = Options.Default.SyslogServerPort;
        Options.Default.LogToSyslog = false;
    }

    [TearDown]
    public void Teardown()
    {
        Options.Default.LogToSyslog = _logToSyslog;
        Options.Default.SyslogServerHost = _syslogHost;
        Options.Default.SyslogServerPort = _syslogPort;
        Logger.Instance.SetLogPath(Logger.DefaultLogPath);
        Directory.Delete(_folder, true);
    }

    private static string Read(string file)
    {
        using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using StreamReader reader = new(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }

    private string[] Files() =>
        Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(_folder, file)).Order().ToArray();

    private void Seed(string suffix, string content) => File.WriteAllText(_log + suffix, content);

    private void SeedFullLog(int missingBytes = 0)
    {
        using FileStream stream = new(_log, FileMode.Create);
        stream.SetLength(MaxFileSize - missingBytes);
    }

    [Test]
    public void LinesLookAsBefore()
    {
        Logger.Instance.SetLogPath(_log);
        Thread thread = new(() =>
        {
            Logger.Instance.Log.Debug("debug");
            Logger.Instance.Log.Info("zażółć {0} €");
            Logger.Instance.Log.Warn("warning");
            Logger.Instance.Log.Error("error");
        });
        thread.Start();
        thread.Join();

        string id = $@"\[{thread.ManagedThreadId}\]";
        Assert.That(Read(_log), Does.Match(
            $@"\A{Time} {id} DEBUG - debug\r\n{Time} {id} INFO  - zażółć \{{0}} €\r\n{Time} {id} WARN  - warning\r\n{Time} {id} ERROR - error\r\n\z"));
    }

    [Test]
    public void OnlyThreadsWithANameOfTheirOwnAreNamed()
    {
        Logger.Instance.SetLogPath(_log);
        Thread thread = new(() => Logger.Instance.Log.Info("named")) { Name = "Worker A" };
        thread.Start();
        thread.Join();
        Task.Run(() => Logger.Instance.Log.Info("pool")).Wait();

        Assert.That(Read(_log), Does.Match(@"\[Worker A\] INFO  - named\r\n.* \[\d+\] INFO  - pool\r\n\z"));
    }

    [Test]
    public void TheFileAndItsFolderExistBeforeTheFirstMessage()
    {
        _log = Path.Combine(_folder, "new", "folder", "a.log");

        Logger.Instance.SetLogPath(_log);

        Assert.That(new FileInfo(_log).Length, Is.Zero);
    }

    [Test]
    public void MessagesAreAppended()
    {
        Seed("", "earlier\r\n");

        Logger.Instance.SetLogPath(_log);
        Logger.Instance.Log.Info("later");

        Assert.That(Read(_log), Does.Match(@"\Aearlier\r\n.* - later\r\n\z"));
    }

    [Test]
    public void ThePathCanChangeWhileTheApplicationRuns()
    {
        string other = Path.Combine(_folder, "other.log");
        Logger.Instance.SetLogPath(_log);
        Logger.Instance.Log.Info("first");

        Logger.Instance.SetLogPath(other);
        Logger.Instance.Log.Info("second");

        Assert.That(Read(_log), Does.EndWith("- first\r\n"));
        Assert.That(Read(other), Does.EndWith("- second\r\n"));
        Assert.That(() => File.Delete(_log), Throws.Nothing, "the earlier log is closed");
    }

    [Test]
    public void ALogThatIsNotFullYetTakesOneMoreMessage()
    {
        SeedFullLog(missingBytes: 1);
        Logger.Instance.SetLogPath(_log);

        Logger.Instance.Log.Info("one");
        Assert.That(Files(), Is.EqualTo(new[] { "Huherko Remote.log" }));

        Logger.Instance.Log.Info("two");
        Assert.That(Files(), Is.EqualTo(new[] { "Huherko Remote.log", "Huherko Remote.log.1" }));
        Assert.That(Read(_log), Does.Match(@"\A.* - two\r\n\z"));
    }

    [Test]
    public void AFullLogIsRolledOverAndFiveBackupsAreKept()
    {
        SeedFullLog();
        for (int number = 1; number <= 5; number++) Seed("." + number, "backup " + number);
        Logger.Instance.SetLogPath(_log);

        Logger.Instance.Log.Info("new");

        Assert.That(Files(), Is.EqualTo(new[] { "" , ".1", ".2", ".3", ".4", ".5" }.Select(suffix => "Huherko Remote.log" + suffix)));
        Assert.That(new FileInfo(_log + ".1").Length, Is.EqualTo(MaxFileSize));
        for (int number = 1; number <= 4; number++) Assert.That(Read(_log + "." + (number + 1)), Is.EqualTo("backup " + number));
        Assert.That(Read(_log), Does.Match(@"\A.* - new\r\n\z"));
    }

    [Test]
    public void NoMessageIsLostWhileABackupIsInUse()
    {
        SeedFullLog();
        Seed(".1", "backup");
        Logger.Instance.SetLogPath(_log);

        using (new FileStream(_log + ".1", FileMode.Open, FileAccess.Read, FileShare.Read))
            Logger.Instance.Log.Info("kept");
        Assert.That(new FileInfo(_log).Length, Is.GreaterThan(MaxFileSize));

        Logger.Instance.Log.Info("new");
        Assert.That(Read(_log), Does.Match(@"\A.* - new\r\n\z"));
        Assert.That(Read(_log + ".2"), Is.EqualTo("backup"));
    }

    [Test]
    public void OtherProgramsCanReadTheLogButNotWriteToIt()
    {
        Logger.Instance.SetLogPath(_log);
        Logger.Instance.Log.Info("text");

        Assert.That(Read(_log), Does.EndWith("- text\r\n"));
        Assert.That(() => new FileStream(_log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite).Dispose(), Throws.InstanceOf<IOException>());
    }

    [Test]
    public void TheLogIsWrittenAsSoonAsAnotherProgramNoLongerUsesIt()
    {
        using (new FileStream(_log, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            Assert.That(() => Logger.Instance.SetLogPath(_log), Throws.Nothing);
            Assert.That(() => Logger.Instance.Log.Info("lost"), Throws.Nothing);
        }

        Logger.Instance.Log.Info("written");

        Assert.That(Read(_log), Does.Match(@"\A.* - written\r\n\z"));
    }

    [Test]
    public void APathThatCannotBeUsedDoesNotStopTheApplication()
    {
        foreach (string path in new[] { "", _folder, Path.Combine(_folder, "file", "a.log") })
        {
            File.WriteAllText(Path.Combine(_folder, "file"), "");
            Assert.That(() => { Logger.Instance.SetLogPath(path); Logger.Instance.Log.Info("text"); }, Throws.Nothing, path);
        }

        Assert.That(Files(), Is.EqualTo(new[] { "file" }));
    }

    [Test]
    public void TheCurrentDirectoryDoesNotMatter()
    {
        string before = Environment.CurrentDirectory;
        string current = Directory.CreateDirectory(Path.Combine(_folder, "current")).FullName;
        // NLog looks for such a file by itself, unless it is told not to.
        File.WriteAllText(Path.Combine(current, "NLog.config"), $"""
            <nlog><targets><target name="x" type="File" fileName="{Path.Combine(_folder, "wrong.txt")}" /></targets>
            <rules><logger name="*" writeTo="x" /></rules></nlog>
            """);
        try
        {
            Environment.CurrentDirectory = current;
            Logger.Instance.SetLogPath(_log);
            Logger.Instance.Log.Info("text");
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }

        Assert.That(Read(_log), Does.EndWith("- text\r\n"));
        Assert.That(Files(), Is.EquivalentTo(new[] { "Huherko Remote.log", @"current\NLog.config" }));
    }

    /// <summary>The file beside the application, as an administrator would change it.</summary>
    private void WithConfiguration(Func<string, string> change, Action<LogFactory, NLog.Logger> action)
    {
        string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Logger.ConfigFileName));
        string changed = change(text);
        Assert.That(changed, Is.Not.EqualTo(text));
        string file = Path.Combine(_folder, "changed.config");
        File.WriteAllText(file, changed);

        using LogFactory factory = new();
        LoggingConfiguration configuration = Logger.Instance.LoadConfiguration(file);
        if (configuration.FindTargetByName<RollingLogFileTarget>(Logger.FileTargetName) is { } target) target.FilePath = _log;
        factory.Configuration = configuration;
        action(factory, factory.GetLogger("Logger"));
    }

    [Test]
    public void AnAdministratorCanChangeTheLevelAndTheLayout()
    {
        WithConfiguration(text => text.Replace("minlevel=\"Debug\"", "minlevel=\"Warn\"").Replace("${message}", "changed ${message}"), (_, log) =>
        {
            log.Info("info");
            log.Warn("warning");
        });

        Assert.That(Read(_log), Does.Match(@"\A.* WARN  - changed warning\r\n\z"));
    }

    [Test]
    public void AnAdministratorCanChangeTheSizeAndTheNumberOfBackups()
    {
        WithConfiguration(text => text.Replace("maxFileSize=\"10485760\"", "maxFileSize=\"10\"").Replace("maxBackups=\"5\"", "maxBackups=\"2\""), (_, log) =>
        {
            for (int number = 1; number <= 5; number++) log.Info(number);
        });

        Assert.That(Files(), Is.EqualTo(new[] { "changed.config", "Huherko Remote.log", "Huherko Remote.log.1", "Huherko Remote.log.2" }));
        Assert.That(Read(_log + ".2"), Does.EndWith("- 3\r\n"));
    }

    [Test]
    public void AnAdministratorCanLetSeveralProgramsWrite()
    {
        WithConfiguration(text => text.Replace("keepFileOpen=\"true\"", "keepFileOpen=\"false\""), (_, log) =>
        {
            log.Info("one");
            File.AppendAllText(_log, "another program\r\n");
            log.Info("two");
        });

        Assert.That(Read(_log), Does.Match(@"\A.* - one\r\nanother program\r\n.* - two\r\n\z"));
    }

    [Test]
    public void WithoutAValidConfigurationNothingIsLogged()
    {
        foreach (string text in new[] { "", "<nlog><targ", "<nlog><targets><target name='LogFile' type='Unknown' /></targets></nlog>" })
            Assert.That(() => WithConfiguration(_ => text, (_, log) => log.Error("text")), Throws.Nothing, text);

        Assert.That(File.Exists(_log), Is.False);
    }

    private static UdpClient StartSyslogServer()
    {
        UdpClient server = new(new IPEndPoint(IPAddress.Loopback, 0));
        server.Client.ReceiveTimeout = 10000;
        Options.Default.LogToSyslog = true;
        Options.Default.SyslogServerHost = "127.0.0.1";
        Options.Default.SyslogServerPort = ((IPEndPoint)server.Client.LocalEndPoint).Port;
        return server;
    }

    private static string Receive(UdpClient server)
    {
        IPEndPoint sender = null;
        return Encoding.UTF8.GetString(server.Receive(ref sender));
    }

    [Test]
    public void SyslogGetsTheMessagesInsteadOfTheFile()
    {
        using UdpClient server = StartSyslogServer();
        Logger.Instance.SetLogPath(_log);

        Logger.Instance.Log.Debug("d");
        Logger.Instance.Log.Info("i");
        Logger.Instance.Log.Warn("w");
        Logger.Instance.Log.Error("e");

        Assert.That(Receive(server), Is.EqualTo($"<15>{SettingsFileInfo.DataFolderName}: DEBUG - d"));
        Assert.That(Receive(server), Is.EqualTo($"<14>{SettingsFileInfo.DataFolderName}: INFO  - i"));
        Assert.That(Receive(server), Is.EqualTo($"<12>{SettingsFileInfo.DataFolderName}: WARN  - w"));
        Assert.That(Receive(server), Is.EqualTo($"<11>{SettingsFileInfo.DataFolderName}: ERROR - e"));
        Assert.That(Read(_log), Is.Empty);

        Options.Default.LogToSyslog = false;
        Logger.Instance.ConfigureSyslog();
        Logger.Instance.Log.Info("back");

        Assert.That(Read(_log), Does.Match(@"\A.* - back\r\n\z"));
        Assert.That(server.Available, Is.Zero);
    }

    [Test]
    public void AnInvalidSyslogServerIsTurnedOffAndTheFileIsUsed()
    {
        Options.Default.LogToSyslog = true;
        Options.Default.SyslogServerHost = "127.0.0.1";
        Options.Default.SyslogServerPort = 0;

        Logger.Instance.SetLogPath(_log);
        Logger.Instance.Log.Info("text");

        Assert.That(Options.Default.LogToSyslog, Is.False);
        Assert.That(Read(_log), Does.Contain(" WARN  - Syslog has been disabled because its server endpoint is invalid.\r\nSystem.ArgumentOutOfRangeException: ")
            .And.EndWith("- text\r\n"));
    }

    [Test]
    public void BuildSyslogTargetChecksThePort([Values(-1, 0, 65536)] int port)
    {
        Assert.That(() => Logger.BuildSyslogTarget("127.0.0.1", port), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void BuildSyslogTargetUsesTheAddressOfTheHost([Values("127.0.0.1", "::1")] string host)
    {
        using SyslogTarget target = Logger.BuildSyslogTarget(host, 514);

        Assert.That(target.Server, Is.EqualTo(new IPEndPoint(IPAddress.Parse(host), 514)));
    }

    [TestCase("a\r\nb", @"a\r\nb", TestName = "Syslog: a line break cannot start another message")]
    [TestCase("\tą€😀~", @"\u0009\u0105\u20ac\ud83d\ude00~", TestName = "Syslog: only visible ASCII characters")]
    public void SyslogPacketsAreAscii(string message, string expected)
    {
        Assert.That(Encoding.ASCII.GetString(SyslogTarget.BuildPacket(LogLevel.Info, "Huherko Remote", message)), Is.EqualTo("<14>Huherko Remote: " + expected));
    }

    [Test]
    public void ALongSyslogMessageIsCutToTheSizeOfAPacket()
    {
        byte[] packet = SyslogTarget.BuildPacket(LogLevel.Info, "Huherko Remote", new string('x', 70000));

        Assert.That(packet, Has.Length.EqualTo(SyslogTarget.MaxPacketSize));
        Assert.That(Encoding.ASCII.GetString(packet), Does.EndWith("x...[truncated]"));
    }
}
