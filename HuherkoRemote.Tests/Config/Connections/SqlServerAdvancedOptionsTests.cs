using System;
using System.Data.Common;
using System.Data.Odbc;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>The advanced options and the setup of the database, on the same server.</summary>
public partial class SqlServerIntegrationTests
{
    // What the program does with the list has to work with each of them.
    [TestCase("SQLMultipleActiveResultSets", false)]
    [TestCase("SQLAlwaysEncrypted", true)]
    [TestCase("SQLPacketSize", 16384)]
    [TestCase("SQLCommandTimeout", 90)]
    [TestCase("SQLConnectTimeout", 60)]
    public void TheListIsSavedAndLoadedWithTheOption(string name, object value)
    {
        OptionsDBsPage.Default[name] = value;

        Save(Tree(PolishConnection(), Connection("second")));
        var loaded = ConnectionsOf(Load());
        loaded[1].Name = "changed";
        Save(Tree(loaded.ToArray()));

        Assert.That(ConnectionsOf(Load()).Select(connection => connection.Name), Is.EqualTo(new[] { Polish, "changed" }));
        Assert.That(ConnectionsOf(Load())[0].Password, Is.EqualTo("Hasło ąę €"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SeveralResultsAtOnceAreAnOption(bool enabled)
    {
        using MSSqlDatabaseConnector connector = Open(new DatabaseConnectionOptions { MultipleActiveResultSets = enabled });
        using DbCommand first = connector.DbCommand("SELECT name FROM sys.all_columns");
        using DbDataReader reader = first.ExecuteReader();
        Assert.That(reader.Read(), Is.True);
        using DbCommand second = connector.DbCommand("SELECT 1");

        if (enabled)
            Assert.That(second.ExecuteScalar(), Is.EqualTo(1));
        else
            Assert.That(second.ExecuteScalar, Throws.TypeOf<OdbcException>());
    }

    [Test]
    public void ACommandEndsAfterItsTime()
    {
        using MSSqlDatabaseConnector connector = Open(new DatabaseConnectionOptions { CommandTimeout = 1 });
        using DbCommand command = connector.DbCommand("WAITFOR DELAY '00:00:20'");
        Stopwatch watch = Stopwatch.StartNew();

        Assert.That(command.ExecuteNonQuery, Throws.TypeOf<OdbcException>());

        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
    }

    // Driver 18.7 is the first one with the keyword. Earlier ones must at least connect.
    [Test]
    public void ThePacketSizeIsTakenIfTheDriverKnowsIt()
    {
        using MSSqlDatabaseConnector connector = Open(new DatabaseConnectionOptions { PacketSize = 16384, MultipleActiveResultSets = false });
        string version = DriverVersion(connector);
        using DbCommand command = connector.DbCommand("SELECT net_packet_size FROM sys.dm_exec_connections WHERE session_id = @@SPID");
        int size = Convert.ToInt32(command.ExecuteScalar());

        TestContext.Out.WriteLine($"{driver} {version}: packets of {size} bytes");
        if (Version.Parse(version) >= new Version(18, 7))
            Assert.That(size, Is.EqualTo(16384));
        else
            Assert.That(size, Is.GreaterThan(0));
    }

    // Only the connection: LocalDB has no enclave, and the attestation begins with the first query that needs one.
    [TestCase(EnclaveAttestation.None, "")]
    [TestCase(EnclaveAttestation.HostGuardianService, "http://hgs.example/Attestation")]
    [TestCase(EnclaveAttestation.AzureAttestation, "https://attestation.example/")]
    public void TheDriverUnderstandsTheOptionsOfAnEnclave(EnclaveAttestation attestation, string url)
    {
        using MSSqlDatabaseConnector connector = Open(new DatabaseConnectionOptions
        {
            AlwaysEncrypted = true, SecureEnclaves = true, Attestation = attestation, AttestationUrl = url
        });
        using DbCommand command = connector.DbCommand("SELECT 1");

        Assert.That(command.ExecuteScalar(), Is.EqualTo(1));
    }

    [Test]
    public async Task TheSetupCreatesADatabaseWithAUserWhoCanSave()
    {
        string database = "Huherko]Test_" + Guid.NewGuid().ToString("N");
        string user = "huherko]'" + Guid.NewGuid().ToString("N")[..8];
        const string password = "Made-up '1] ąę;";
        _logins.Add(user.Replace("]", "]]"));
        DatabaseSetup setup = new("mssql", Server, database, "", "", true, new DatabaseConnectionOptions());
        try
        {
            string created = setup.Create(user, password);
            string again = setup.Create(user, "another password");

            Assert.That(created, Does.Contain(string.Format(Language.DatabaseSetupDatabaseCreated, database))
                                     .And.Contain(string.Format(Language.DatabaseSetupUserCreated, user)));
            Assert.That(again, Does.Contain(string.Format(Language.DatabaseSetupDatabaseExists, database))
                                   .And.Contain(string.Format(Language.DatabaseSetupUserExists, user)));
            Assert.That(await Test(database, user, password), Is.EqualTo(ConnectionTestResult.ConnectionSucceded));

            (OptionsDBsPage.Default.SQLDatabaseName, OptionsDBsPage.Default.SQLUser) = (database, user);
            OptionsDBsPage.Default.SQLPass = HuherkoRemote.Security.OptionPasswords.Protect(password);
            Save(Tree(Connection("by the new user")));
            Save(Tree(Connection("replaced")));
            Assert.That(ConnectionsOf(Load()).Single().Name, Is.EqualTo("replaced"));
            Assert.That(setup.Verify(), Does.StartWith(Language.DatabaseSetupComplete.Split("{0}")[0]));
        }
        finally
        {
            Execute("master", $"ALTER DATABASE [{database.Replace("]", "]]")}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database.Replace("]", "]]")}]");
        }
    }

    [Test]
    public void TheSetupSaysWhatIsMissingAndChangesNothing()
    {
        DatabaseSetup setup = new("mssql", Server, _database, "", "", true, new DatabaseConnectionOptions());
        Assert.That(setup.Verify(), Is.EqualTo(Language.DatabaseSetupNoTables));
        Assert.That(Query("SELECT COUNT(*) FROM sys.tables"), Is.EqualTo(0));

        Save(Tree(Connection("kept")));
        Execute(_database, "ALTER TABLE tblCons DROP COLUMN Hostname");

        Assert.That(setup.Verify(), Does.Contain("tblCons.Hostname"));
        Assert.That(Query("SELECT Name FROM tblCons"), Is.EqualTo("kept"));
    }

    private MSSqlDatabaseConnector Open(DatabaseConnectionOptions options)
    {
        MSSqlDatabaseConnector connector = new(Server, _database, "", "", true, options: options);
        connector.Connect();
        return connector;
    }

    private static string DriverVersion(MSSqlDatabaseConnector connector)
    {
        string file = ((OdbcConnection)connector.DbConnection()).Driver;
        string path = System.IO.Path.Combine(Environment.SystemDirectory, file);
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        // 2018.183.1.1 stands for 18.3.1.1
        TestContext.Out.WriteLine($"{file}: {info.FileVersion}, {info.ProductVersion}");
        return $"{info.FileMinorPart / 10}.{info.FileMinorPart % 10}";
    }
}
