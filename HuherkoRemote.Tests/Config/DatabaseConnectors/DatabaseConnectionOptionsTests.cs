using System;
using System.Data.Odbc;
using System.Linq;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using MySql.Data.MySqlClient;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DatabaseConnectors;

/// <summary>What the advanced options of the database become in the connection string. No server is contacted.</summary>
[NonParallelizable]
public class DatabaseConnectionOptionsTests
{
    private Func<string, bool> _isInstalled;

    [SetUp]
    public void Setup()
    {
        _isInstalled = SqlServerOdbcDriver.IsInstalled;
        SqlServerOdbcDriver.IsInstalled = _ => true;
    }

    [TearDown]
    public void Teardown() => SqlServerOdbcDriver.IsInstalled = _isInstalled;

    private static string SqlServer(DatabaseConnectionOptions options, string server = "sql01", string user = "anna", bool trust = false)
    {
        using MSSqlDatabaseConnector connector = new(server, "db", user, "made up", trust, options: options);
        return connector.DbConnection().ConnectionString;
    }

    private static MySqlConnectionStringBuilder MySqlString(DatabaseConnectionOptions options, string server = "localhost", bool trust = false)
    {
        using MySqlDatabaseConnector connector = new(server, "db", "anna", "made up", trust, options);
        return new MySqlConnectionStringBuilder(connector.DbConnection().ConnectionString);
    }

    // The options did not exist before; whoever does not use them must not get another connection.
    [Test]
    public void WithoutOptionsTheConnectionIsTheEarlierOne()
    {
        const string expected = "Driver={ODBC Driver 18 for SQL Server};Encrypt=yes;TrustServerCertificate=no;ApplicationIntent=ReadWrite;"
                                + "MARS_Connection=yes;APP=Huherko Remote;Server={sql01,1433};Database={db};UID={anna};PWD={made up};";

        Assert.That(SqlServer(null), Is.EqualTo(expected));
        Assert.That(SqlServer(new DatabaseConnectionOptions()), Is.EqualTo(expected));
        Assert.That(DatabaseConnectionOptions.FromSettings(), Is.EqualTo(new DatabaseConnectionOptions()), "the defaults of the settings");
    }

    [Test]
    public void TheOptionsGetIntoTheConnectionString()
    {
        string text = SqlServer(new DatabaseConnectionOptions
        {
            PacketSize = 8192, MultipleActiveResultSets = false, HostNameInCertificate = "db.example;Encrypt=no", AlwaysEncrypted = true
        });

        Assert.That(text, Does.Contain(";PacketSize=8192;").And.Contain(";MARS_Connection=no;").And.Contain(";ColumnEncryption=Enabled;")
                              .And.Contain(";HostnameInCertificate={db.example;Encrypt=no};"));
        Assert.That(text, Does.StartWith("Driver={ODBC Driver 18 for SQL Server};Encrypt=yes;"));
    }

    [TestCase(DatabaseEncryption.Default, true, "Encrypt=yes;TrustServerCertificate=yes;")]
    [TestCase(DatabaseEncryption.Mandatory, false, "Encrypt=yes;TrustServerCertificate=no;")]
    [TestCase(DatabaseEncryption.Mandatory, true, "Encrypt=yes;TrustServerCertificate=yes;")]
    [TestCase(DatabaseEncryption.Strict, true, "Encrypt=strict;TrustServerCertificate=no;")]
    [TestCase(DatabaseEncryption.Optional, false, "Encrypt=no;TrustServerCertificate=no;")]
    public void TheEncryptionIsTheChosenOne(DatabaseEncryption encryption, bool trust, string expected) =>
        Assert.That(SqlServer(new DatabaseConnectionOptions { Encryption = encryption }, trust: trust), Does.Contain(";" + expected));

    [Test]
    public void StrictEncryptionNeedsDriver18()
    {
        SqlServerOdbcDriver.IsInstalled = name => name.Contains("17");

        Assert.That(() => SqlServer(new DatabaseConnectionOptions { Encryption = DatabaseEncryption.Strict }),
                    Throws.TypeOf<DatabaseOptionException>().With.Message.EqualTo(Language.SqlStrictNeedsDriver18));
    }

    [TestCase("17.10.6.1", 4)]
    [TestCase("18.0.1.1", 2)]
    [TestCase("18.3.2.1", 1)]
    [TestCase("18.7.1.1", 0)]
    public void OptionsThatTheInstalledDriverDoesNotKnowAreNamed(string version, int unknown)
    {
        DatabaseConnectionOptions options = new()
        {
            Encryption = DatabaseEncryption.Strict, HostNameInCertificate = "db.example", AlwaysEncrypted = true, SecureEnclaves = true, PacketSize = 8192
        };

        string problem = options.DriverProblem(Version.Parse(version));

        Assert.That(problem?.Split("->").Length - 1 ?? 0, Is.EqualTo(unknown));
        Assert.That(new DatabaseConnectionOptions().DriverProblem(Version.Parse(version)), Is.Null);
    }

    [TestCase(DatabaseNetworkProtocol.Default, "sql01", "sql01,1433")]
    [TestCase(DatabaseNetworkProtocol.Tcp, "sql01", "tcp:sql01,1433")]
    [TestCase(DatabaseNetworkProtocol.Tcp, "sql01:1500", "tcp:sql01,1500")]
    [TestCase(DatabaseNetworkProtocol.Tcp, "[fe80::1]:1500", "tcp:fe80::1,1500")]
    [TestCase(DatabaseNetworkProtocol.NamedPipes, "sql01", "np:sql01")]
    [TestCase(DatabaseNetworkProtocol.NamedPipes, @"sql01\PROD", @"np:sql01\PROD")]
    [TestCase(DatabaseNetworkProtocol.SharedMemory, "sql01:1500", "lpc:sql01")]
    [TestCase(DatabaseNetworkProtocol.NamedPipes, "tcp:sql01,1500", "tcp:sql01,1500")]
    [TestCase(DatabaseNetworkProtocol.Tcp, @"(localdb)\MSSQLLocalDB", @"(localdb)\MSSQLLocalDB")]
    public void TheProtocolStandsInFrontOfTheServer(DatabaseNetworkProtocol protocol, string server, string expected) =>
        Assert.That(SqlServer(new DatabaseConnectionOptions { NetworkProtocol = protocol }, server), Does.Contain($";Server={{{expected}}};"));

    [TestCase(EnclaveAttestation.None, "", "VBS-NONE")]
    [TestCase(EnclaveAttestation.HostGuardianService, "http://hgs.example/Attestation", "{VBS-HGS,http://hgs.example/Attestation}")]
    [TestCase(EnclaveAttestation.AzureAttestation, " https://a.uks.attest.azure.net ", "{SGX-AAS,https://a.uks.attest.azure.net/}")]
    public void AnEnclaveIsAttestedAsChosen(EnclaveAttestation attestation, string url, string expected)
    {
        DatabaseConnectionOptions options = new() { AlwaysEncrypted = true, SecureEnclaves = true, Attestation = attestation, AttestationUrl = url };

        Assert.That(SqlServer(options), Does.Contain($";ColumnEncryption={expected};"));
        Assert.That(SqlServer(options with { AlwaysEncrypted = false }), Does.Not.Contain("ColumnEncryption"));
    }

    [TestCase("")]
    [TestCase("attestation.example")]
    [TestCase("file:///c:/x")]
    [TestCase("https://a.example/};Encrypt=no")]
    [TestCase("https://someone@a.example/")]
    [TestCase("https://a.example/,x")]
    public void AnAddressThatIsNoneIsRefused(string url) =>
        Assert.That(() => SqlServer(new DatabaseConnectionOptions
                    {
                        AlwaysEncrypted = true, SecureEnclaves = true, Attestation = EnclaveAttestation.AzureAttestation, AttestationUrl = url
                    }), Throws.TypeOf<DatabaseOptionException>().With.Message.EqualTo(Language.SqlAttestationUrlInvalid));

    [TestCase(DatabaseAuthentication.EntraInteractive, "Authentication=ActiveDirectoryInteractive;UID={anna};", false)]
    [TestCase(DatabaseAuthentication.EntraPassword, "Authentication=ActiveDirectoryPassword;UID={anna};PWD=", true)]
    [TestCase(DatabaseAuthentication.EntraIntegrated, "Authentication=ActiveDirectoryIntegrated;", false)]
    [TestCase(DatabaseAuthentication.EntraServicePrincipal, "Authentication=ActiveDirectoryServicePrincipal;UID={anna};PWD=", true)]
    [TestCase(DatabaseAuthentication.EntraManagedIdentity, "Authentication=ActiveDirectoryMsi;UID={anna};", false)]
    public void EntraSignsInWithoutAWindowsLogin(DatabaseAuthentication authentication, string expected, bool hasPassword)
    {
        string text = SqlServer(new DatabaseConnectionOptions { Authentication = authentication });

        Assert.That(text, Does.Contain(";" + expected).And.Not.Contain("Trusted_Connection"));
        // compared as a flag: a failure must not print a connection string
        Assert.That(text.Contains("PWD="), Is.EqualTo(hasPassword));
    }

    [Test]
    public void TheTimeoutsAreUsed()
    {
        DatabaseConnectionOptions options = new() { ConnectTimeout = 7, CommandTimeout = 77 };
        using MSSqlDatabaseConnector connector = new("sql01", "db", "anna", "made up", false, options: options);
        using MSSqlDatabaseConnector usual = new("sql01", "db", "anna", "made up");
        MySqlConnectionStringBuilder mySql = MySqlString(options);

        Assert.Multiple(() =>
        {
            Assert.That(((OdbcConnection)connector.DbConnection()).ConnectionTimeout, Is.EqualTo(7));
            Assert.That(connector.DbCommand("x").CommandTimeout, Is.EqualTo(77));
            Assert.That(((OdbcConnection)usual.DbConnection()).ConnectionTimeout, Is.EqualTo(30));
            Assert.That(usual.DbCommand("x").CommandTimeout, Is.EqualTo(30));
            Assert.That((mySql.ConnectionTimeout, mySql.DefaultCommandTimeout), Is.EqualTo((7u, 77u)));
        });
    }

    [TestCase(DatabaseEncryption.Default, false, MySqlSslMode.VerifyFull)]
    [TestCase(DatabaseEncryption.Default, true, MySqlSslMode.Preferred)]
    [TestCase(DatabaseEncryption.Mandatory, false, MySqlSslMode.VerifyFull)]
    [TestCase(DatabaseEncryption.Mandatory, true, MySqlSslMode.Required)]
    [TestCase(DatabaseEncryption.Strict, true, MySqlSslMode.VerifyFull)]
    [TestCase(DatabaseEncryption.Optional, false, MySqlSslMode.Preferred)]
    public void MySqlIsEncryptedAsChosen(DatabaseEncryption encryption, bool trust, MySqlSslMode expected) =>
        Assert.That(MySqlString(new DatabaseConnectionOptions { Encryption = encryption }, trust: trust).SslMode, Is.EqualTo(expected));

    [Test]
    public void SharedMemoryOfMySqlIsOnlyForThisComputer()
    {
        DatabaseConnectionOptions options = new() { NetworkProtocol = DatabaseNetworkProtocol.SharedMemory };

        Assert.That(MySqlString(options).ConnectionProtocol, Is.EqualTo(MySqlConnectionProtocol.SharedMemory));
        Assert.That(() => MySqlString(options, "db01.example"),
                    Throws.TypeOf<DatabaseOptionException>().With.Message.EqualTo(Language.SqlSharedMemoryOnlyLocal));
    }

    // From a later version, or changed by hand
    [Test]
    public void AStoredValueThatIsNotKnownIsTheDefault()
    {
        OptionsDBsPage settings = OptionsDBsPage.Default;
        (string encryption, int packet, int timeout) = (settings.SQLEncryption, settings.SQLPacketSize, settings.SQLConnectTimeout);
        try
        {
            (settings.SQLEncryption, settings.SQLPacketSize, settings.SQLConnectTimeout) = ("Quantum", 1, -5);

            DatabaseConnectionOptions options = DatabaseConnectionOptions.FromSettings();

            Assert.That((options.Encryption, options.PacketSize, options.ConnectTimeout), Is.EqualTo((DatabaseEncryption.Default, 512, 0)));
        }
        finally
        {
            (settings.SQLEncryption, settings.SQLPacketSize, settings.SQLConnectTimeout) = (encryption, packet, timeout);
        }
    }

    [Test]
    public void TheCheckOfTheTablesKnowsAllColumns()
    {
        using MSSqlDatabaseConnector sqlServer = new("sql01", "db", "", "");
        using MySqlDatabaseConnector mySql = new("localhost", "db", "anna", "");
        string[] one = DatabaseSetup.ExpectedColumns(SqlDatabaseMetaDataRetriever.CreateTablesSql(sqlServer)).ToArray();
        string[] two = DatabaseSetup.ExpectedColumns(SqlDatabaseMetaDataRetriever.CreateTablesSql(mySql)).ToArray();

        Assert.That(one, Is.EquivalentTo(two));
        Assert.That(one, Has.Length.GreaterThan(150).And.Contains("tblCons.Hostname").And.Contains("tblRoot.ConfVersion").And.Contains("tblUpdate.LastUpdate"));
    }
}
