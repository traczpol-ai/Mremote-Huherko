using System;
using System.Diagnostics;
using System.Linq;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using MySql.Data.MySqlClient;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>The advanced options and the setup of the database, on the same server.</summary>
public partial class MySqlIntegrationTests
{
    [TestCase("SQLNetworkProtocol", "Tcp")]
    [TestCase("SQLNetworkProtocol", "NamedPipes")]
    [TestCase("SQLNetworkProtocol", "SharedMemory")]
    [TestCase("SQLEncryption", "Mandatory")]
    [TestCase("SQLEncryption", "Optional")]
    [TestCase("SQLCommandTimeout", 90)]
    [TestCase("SQLConnectTimeout", 60)]
    public void TheListIsSavedAndLoadedWithTheOption(string name, object value)
    {
        OptionsDBsPage.Default[name] = value;

        Save("with the option", 2);

        Assert.That(Load(), Is.EquivalentTo(new[] { "with the option 0", "with the option 1" }));
    }

    [Test]
    public void ACommandEndsAfterItsTime()
    {
        using MySqlDatabaseConnector connector = new(Server, _database, "root", "", true, new DatabaseConnectionOptions { CommandTimeout = 1 });
        connector.Connect();
        using var command = connector.DbCommand("SELECT COUNT(*) FROM information_schema.columns a, information_schema.columns b, information_schema.columns c WHERE SLEEP(20) = 0");
        Stopwatch watch = Stopwatch.StartNew();

        Assert.That(command.ExecuteScalar, Throws.InstanceOf<MySqlException>());

        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
    }

    [Test]
    public void TheSetupCreatesADatabaseWithAUserWhoCanSave()
    {
        string database = "huherko_%`" + Guid.NewGuid().ToString("N")[..8];
        string user = @"a'\b" + Guid.NewGuid().ToString("N")[..8];
        const string password = @"Made-up '1\ ;""";
        DatabaseSetup setup = new("mysql", Server, database, "root", "", true, new DatabaseConnectionOptions());
        try
        {
            string created = setup.Create(user, password);
            string again = setup.Create(user, "another password");

            Assert.That(created, Does.Contain(string.Format(Language.DatabaseSetupDatabaseCreated, database))
                                     .And.Contain(string.Format(Language.DatabaseSetupUserCreated, user)));
            Assert.That(again, Does.Contain(string.Format(Language.DatabaseSetupUserExists, user)));

            (OptionsDBsPage.Default.SQLDatabaseName, OptionsDBsPage.Default.SQLUser) = (database, user);
            OptionsDBsPage.Default.SQLPass = OptionPasswords.Protect(password);
            Save("by the new user", 1);
            Save("replaced", 1);
            Assert.That(Load(), Is.EqualTo(new[] { "replaced 0" }));
            Assert.That(setup.Verify(), Does.StartWith(Language.DatabaseSetupComplete.Split("{0}")[0]));
        }
        finally
        {
            Execute("mysql", $"DROP DATABASE IF EXISTS `{database.Replace("`", "``")}`");
            Execute("mysql", $"DROP USER IF EXISTS '{MySqlHelper.EscapeString(user)}'@'%'");
        }
    }

    [Test]
    public void TheSetupSaysWhatIsMissing()
    {
        DatabaseSetup setup = new("mysql", Server, _database, "root", "", true, new DatabaseConnectionOptions());
        Assert.That(setup.Verify(), Is.EqualTo(Language.DatabaseSetupNoTables));

        Save("kept", 1);
        Execute(_database, "ALTER TABLE tblCons DROP COLUMN Hostname");

        Assert.That(setup.Verify(), Does.Contain("tblCons.Hostname"));
        Assert.That(Owners().Single(), Is.EqualTo("kept"));
    }
}
