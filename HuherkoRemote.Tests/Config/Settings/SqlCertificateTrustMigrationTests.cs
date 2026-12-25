using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings;

/// <summary>
/// Verifying the SQL Server certificate must not cut off a SQL Server login that is already set
/// up, for example against a self-signed certificate, and must apply to everything set up later.
/// </summary>
[SupportedOSPlatform("windows")]
public class SqlCertificateTrustMigrationTests
{
    private bool _useSqlServer;
    private string _serverType;
    private string _host;
    private string _user;
    private bool _trustServerCertificate;
    private bool _migrated;
    private bool _mySqlMigrated;
    private MessageCollector _messages;

    private static OptionsDBsPage Options => OptionsDBsPage.Default;

    [SetUp]
    public void Setup()
    {
        _useSqlServer = Options.UseSQLServer;
        _serverType = Options.SQLServerType;
        _host = Options.SQLHost;
        _user = Options.SQLUser;
        _trustServerCertificate = Options.SQLTrustServerCertificate;
        _migrated = Options.SQLTrustServerCertificateMigrated;
        _mySqlMigrated = Options.SQLTrustServerCertificateMySqlMigrated;
        _messages = new MessageCollector();
    }

    [TearDown]
    public void Teardown()
    {
        Options.UseSQLServer = _useSqlServer;
        Options.SQLServerType = _serverType;
        Options.SQLHost = _host;
        Options.SQLUser = _user;
        Options.SQLTrustServerCertificate = _trustServerCertificate;
        Options.SQLTrustServerCertificateMigrated = _migrated;
        Options.SQLTrustServerCertificateMySqlMigrated = _mySqlMigrated;
        // the migration saves
        Options.Save();
    }

    /// <summary>The options as a version without the certificate option left them.</summary>
    private static void StoreEarlierOptions(string serverType, string host, string user, bool useSqlServer = true)
    {
        Options.UseSQLServer = useSqlServer;
        Options.SQLServerType = serverType;
        Options.SQLHost = host;
        Options.SQLUser = user;
        Options.SQLTrustServerCertificate = false;
        Options.SQLTrustServerCertificateMigrated = false;
        Options.SQLTrustServerCertificateMySqlMigrated = false;
    }

    private void Migrate() => SqlCertificateTrustMigration.RunIfNeeded(Options, _messages);

    private int Warnings => _messages.Messages.Count(message => message.Class == MessageClass.WarningMsg);

    [TestCase(true)]
    [TestCase(false)]
    public void ExistingSqlServerLoginKeepsTrustingTheCertificate(bool useSqlServer)
    {
        StoreEarlierOptions("mssql", "sql01.example.local", "huherko_login", useSqlServer);

        Migrate();

        Assert.Multiple(() =>
        {
            Assert.That(Options.SQLTrustServerCertificate, Is.True);
            Assert.That(Options.SQLTrustServerCertificateMigrated, Is.True);
            Assert.That(Warnings, Is.EqualTo(1));
        });
    }

    // Windows authentication, a new installation, a login without a server, another database
    [TestCase("mssql", "sql01.example.local", "")]
    [TestCase("mssql", "", "")]
    [TestCase("mssql", "", "huherko_login")]
    [TestCase("mysql", "", "huherko_login")]
    [TestCase("odbc", "sql01.example.local", "huherko_login")]
    public void WithoutAnExistingSqlServerLoginTheCertificateIsVerified(string serverType, string host, string user)
    {
        StoreEarlierOptions(serverType, host, user);

        Migrate();

        Assert.Multiple(() =>
        {
            Assert.That(Options.SQLTrustServerCertificate, Is.False);
            Assert.That(Options.SQLTrustServerCertificateMigrated, Is.True);
            Assert.That(Warnings, Is.Zero);
        });
    }

    // The first mark is set when a version that verified only SQL Server certificates has run before.
    [TestCase("mysql", true)]
    [TestCase("mysql", false)]
    [TestCase("MySQL - developed by Oracle", true)]
    public void ExistingMySqlServerKeepsBeingAcceptedUnverified(string serverType, bool sqlServerMigrated)
    {
        StoreEarlierOptions(serverType, "db01.example.local", "huherko_login");
        Options.SQLTrustServerCertificateMigrated = sqlServerMigrated;

        Migrate();

        Assert.Multiple(() =>
        {
            Assert.That(Options.SQLTrustServerCertificate, Is.True);
            Assert.That(Options.SQLTrustServerCertificateMySqlMigrated, Is.True);
            Assert.That(_messages.Messages.Single(message => message.Class == MessageClass.WarningMsg).Text, Does.Contain("MySQL"));
        });

        Options.SQLTrustServerCertificate = false;
        Migrate();
        Assert.That(Options.SQLTrustServerCertificate, Is.False);
    }

    [Test]
    public void TheChoiceForSqlServerIsKeptWhenMySqlIsDecided()
    {
        StoreEarlierOptions("mssql", "sql01.example.local", "huherko_login");
        Options.SQLTrustServerCertificateMigrated = true;

        Migrate();

        Assert.That(Options.SQLTrustServerCertificate, Is.False);
        Assert.That(Options.SQLTrustServerCertificateMySqlMigrated, Is.True);
        Assert.That(Warnings, Is.Zero);
    }

    [Test]
    public void SqlServerLoginSetUpAfterTheFirstStartVerifiesTheCertificate()
    {
        StoreEarlierOptions("mssql", "", "");
        Migrate();

        Options.SQLHost = "sql01.example.local";
        Options.SQLUser = "huherko_login";
        Migrate();

        Assert.That(Options.SQLTrustServerCertificate, Is.False);
        Assert.That(Warnings, Is.Zero);
    }

    [Test]
    public void ChoiceMadeAfterTheMigrationIsKept()
    {
        StoreEarlierOptions("mssql", "sql01.example.local", "huherko_login");
        Migrate();

        Options.SQLTrustServerCertificate = false;
        Migrate();

        Assert.That(Options.SQLTrustServerCertificate, Is.False);
        Assert.That(Warnings, Is.EqualTo(1));
    }

    [Test]
    public void LoginImportedFromAnEarlierVersionKeepsTrustingTheCertificate()
    {
        StoreEarlierOptions("mssql", "", "", useSqlServer: false);
        string folder = Path.Combine(Path.GetTempPath(), $"huherkosqltrust_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            // a user.config written before the certificate option existed
            string file = Path.Combine(folder, "user.config");
            File.WriteAllText(file, "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><userSettings><mRemoteNG.Settings>"
                + Setting("UseSQLServer", "True") + Setting("SQLHost", "sql01.example.local") + Setting("SQLUser", "huherko_login")
                + "</mRemoteNG.Settings></userSettings></configuration>");

            Settings176Importer.Import(file, [Options], folder);
            Migrate();

            Assert.That(Options.SQLHost, Is.EqualTo("sql01.example.local"));
            Assert.That(Options.SQLTrustServerCertificate, Is.True);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static string Setting(string name, string value) =>
        $"<setting name=\"{name}\" serializeAs=\"String\"><value>{value}</value></setting>";
}
