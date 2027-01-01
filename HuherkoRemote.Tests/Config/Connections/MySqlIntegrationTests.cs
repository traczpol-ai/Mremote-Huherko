using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>
/// Saves at the same time on a real MySQL server: the one in HUHERKO_TEST_MYSQL (host:port), signed in to as root without a
/// password. The tests create a database of their own there and drop it. Without the variable they are ignored. The
/// validation workflow sets it and fails when they did not run.
/// </summary>
[NonParallelizable]
[Category("MySql")]
public partial class MySqlIntegrationTests
{
    private static readonly string Server = Environment.GetEnvironmentVariable("HUHERKO_TEST_MYSQL") ?? "";
    private static readonly string[] SettingNames = ["SQLServerType", "SQLHost", "SQLDatabaseName", "SQLUser", "SQLPass", "SQLReadOnly", "SQLTrustServerCertificate",
         "SQLConnectTimeout", "SQLCommandTimeout", "SQLNetworkProtocol", "SQLEncryption"];

    private readonly Dictionary<string, object> _settings = [];
    private string _database;

    [SetUp]
    public void SetUp()
    {
        if (Server.Length == 0)
            Assert.Ignore("HUHERKO_TEST_MYSQL does not name a MySQL server.");

        OptionsDBsPage settings = OptionsDBsPage.Default;
        foreach (string name in SettingNames)
            _settings[name] = settings[name];
        _database = "huherko_test_" + Guid.NewGuid().ToString("N");
        settings.SQLServerType = "mysql";
        settings.SQLHost = Server;
        settings.SQLDatabaseName = _database;
        settings.SQLUser = "root";
        settings.SQLPass = "";
        settings.SQLReadOnly = false;
        settings.SQLTrustServerCertificate = true;
        Execute("mysql", $"CREATE DATABASE {_database}");
    }

    [TearDown]
    public void TearDown()
    {
        if (_settings.Count == 0)
            return;

        Execute("mysql", $"DROP DATABASE {_database}");
        foreach (string name in SettingNames)
            OptionsDBsPage.Default[name] = _settings[name];
        _settings.Clear();
    }

    [Test]
    public void ASavedListIsLoadedAgainAndReplaced()
    {
        Save("first", 3);
        Assert.That(Load(), Is.EquivalentTo(new[] { "first 0", "first 1", "first 2" }));

        Save("second", 2);

        Assert.That(Load(), Is.EquivalentTo(new[] { "second 0", "second 1" }));
        Assert.That(Count("tblRoot"), Is.EqualTo(1));
        Assert.That(Count("tblUpdate"), Is.EqualTo(1));
        // The server numbers the rows, also those that were added to a list that was there.
        Assert.That(Execute(_database, "SELECT COUNT(*) FROM tblCons WHERE ID < 1"), Is.EqualTo(0));
    }

    [Test]
    public void SavesAtTheSameTimeLeaveTheListOfOneOfThem()
    {
        Save("start", 20);
        for (int round = 0; round < 10; round++)
        {
            Task.WaitAll(Enumerable.Range(0, 4).Select(user => Task.Run(() => Save($"user{user}", 20))).ToArray());

            Assert.That(Owners(), Has.Count.EqualTo(1), $"round {round}");
            Assert.That(Count("tblCons"), Is.EqualTo(20), $"round {round}");
            Assert.That(Count("tblRoot"), Is.EqualTo(1), $"round {round}");
        }
    }

    [Test]
    public void FirstStartsAtTheSameTimeMakeOneDatabase()
    {
        for (int round = 0; round < 5; round++)
        {
            Task.WaitAll(Enumerable.Range(0, 6).Select(user => Task.Run(() =>
            {
                if (user < 2) Load();
                else Save($"user{user}", 20);
            })).ToArray());

            Assert.That(Owners(), Has.Count.EqualTo(1), $"round {round}");
            Assert.That(Count("tblCons"), Is.EqualTo(20), $"round {round}");
            Assert.That(Count("tblRoot"), Is.EqualTo(1), $"round {round}");
            Execute(_database, "DROP TABLE tblCons, tblRoot, tblUpdate");
        }
    }

    [Test]
    public void ConnectionsWithoutTheRootTableAreNeverDeleted()
    {
        Save("kept", 2);
        Execute(_database, "DROP TABLE tblRoot");

        Assert.Throws<InvalidOperationException>(() => Load());
        Assert.Throws<InvalidOperationException>(() => Save("lost", 2));

        Assert.That(Owners(), Is.EqualTo(new[] { "kept" }));
    }

    [Test]
    public void ConnectionsWithoutTheRootRowAreOnlyReplacedByASave()
    {
        Save("kept", 2);
        Execute(_database, "DELETE FROM tblRoot");

        Assert.Throws<InvalidOperationException>(() => Load());
        Assert.That(Count("tblRoot"), Is.Zero);
        Assert.That(Owners(), Is.EqualTo(new[] { "kept" }));

        Save("later", 1);
        Assert.That(Load(), Is.EqualTo(new[] { "later 0" }));
    }

    [Test]
    public void AnInterruptedCreationIsCompleted()
    {
        Load();
        Execute(_database, "DROP TABLE tblRoot, tblUpdate");

        Save("first", 1);

        Assert.That(Load(), Is.EqualTo(new[] { "first 0" }));
    }

    [Test]
    public void UpgradesAtTheSameTimeHappenOnce()
    {
        Save("kept", 1);
        DropNewestColumns();
        Execute(_database, "ALTER TABLE tblCons DROP COLUMN RedirectWebAuthn, DROP COLUMN InheritRedirectWebAuthn, DROP COLUMN TerminalBackend, DROP COLUMN InheritTerminalBackend, DROP COLUMN PluginData");
        Execute(_database, "UPDATE tblRoot SET ConfVersion = '3.0'");
        int before = Runtime.MessageCollector.Messages.Count();

        Task<List<string>>[] clients = Enumerable.Range(0, 4).Select(_ => Task.Run(Load)).ToArray();
        Task.WaitAll(clients);

        Assert.That(clients.Select(client => client.Result.Single()), Is.All.EqualTo("kept 0"));
        Assert.That(Runtime.MessageCollector.Messages.Skip(before).Where(message => message.Class == HuherkoRemote.Messages.MessageClass.ErrorMsg).Select(message => message.Text), Is.Empty);
        Assert.That(Execute(_database, "SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        Save("later", 1);
        Assert.That(Load(), Is.EqualTo(new[] { "later 0" }));
    }

    [Test]
    public void EverySavedPropertyIsLoadedAgain()
    {
        ConnectionInfo saved = ConnectionInfoSamples.WithEveryProperty("value");
        ConnectionInfo inheriting = ConnectionInfoSamples.WithEveryInheritance();

        Save(saved, inheriting);
        Dictionary<string, ConnectionInfo> loaded = LoadConnections().ToDictionary(c => c.ConstantID);

        Assert.Multiple(() =>
        {
            ConnectionInfoSamples.AssertSameProperties(saved, loaded[saved.ConstantID]);
            ConnectionInfoSamples.AssertSameInheritance(saved, loaded[saved.ConstantID]);
            ConnectionInfoSamples.AssertSameInheritance(inheriting, loaded[inheriting.ConstantID]);
        });
    }

    // MySQL cannot take back new columns, so the upgrade may have ended before the version was written.
    [Test]
    public void AnUpgradeIsCompletedAlsoIfTheColumnsAreThere([Values] bool columnsAreThere)
    {
        Save("kept", 1);
        if (!columnsAreThere) DropNewestColumns();
        Execute(_database, "UPDATE tblRoot SET ConfVersion = '3.3'");

        Assert.That(Load(), Is.EqualTo(new[] { "kept 0" }));

        Assert.That(Execute(_database, "SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        ConnectionInfo saved = ConnectionInfoSamples.WithEveryProperty("value");
        Save(saved);
        ConnectionInfoSamples.AssertSameProperties(saved, LoadConnections().Single());
    }

    // Made by the scripts and programs that were released, see OldSchema.
    [TestCaseSource(typeof(OldSchema), nameof(OldSchema.Names), new object[] { "mysql" })]
    public void TablesOfAReleasedVersionAreUpgradedWithTheirConnections(string schema)
    {
        using (IDatabaseConnector connector = Connect(_database))
            OldSchema.Create(connector, schema);
        int before = Runtime.MessageCollector.Messages.Count();

        ConnectionInfo loaded = LoadConnections().Single();

        Assert.That(Runtime.MessageCollector.Messages.Skip(before).Where(message => message.Class == HuherkoRemote.Messages.MessageClass.ErrorMsg).Select(message => message.Text), Is.Empty);
        Assert.That(Execute(_database, "SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        Assert.That((loaded.Name, loaded.Hostname, loaded.Domain), Is.EqualTo(("old", "host.example", "FIRMA")));
        Assert.That(loaded.Password, Is.EqualTo("made-up password"));
        Assert.That(loaded.RedirectDiskDrives, Is.EqualTo(HuherkoRemote.Connection.Protocol.RDP.RDPDiskDrives.Local));
        Assert.That(loaded.RenderingEngine, Is.EqualTo(HuherkoRemote.Connection.Protocol.Http.HTTPBase.RenderingEngine.EdgeChromium));

        ConnectionInfo saved = ConnectionInfoSamples.WithEveryProperty("value");
        Save(saved);
        ConnectionInfoSamples.AssertSameProperties(saved, LoadConnections().Single());
    }

    // As in the SQL Server tests: the client holds a row in the middle and then puts the later ones first. It must not become
    // the victim of a deadlock because of our save, which waits meanwhile.
    [Test]
    public void ASaveReplacesAllRowsOfAnEarlierVersionThatIsStillSaving()
    {
        for (int round = 0; round < 10; round++)
        {
            Save("earlier", 20);
            using IDatabaseConnector other = Connect(_database);
            using DbTransaction transaction = other.DbConnection().BeginTransaction();
            string held = (string)Execute(other, transaction, "SELECT ConstantID FROM tblCons ORDER BY ConstantID LIMIT 1 OFFSET 9");
            Execute(other, transaction, $"UPDATE tblCons SET Description = 'held' WHERE ConstantID = '{held}'");

            Task task = Task.Run(() => Save("ours", 2));
            WaitForOurLock(task);
            Execute(other, transaction, $"UPDATE tblCons SET ConstantID = CONCAT('!', ConstantID) WHERE ConstantID > '{held}'");
            Assert.That(task.IsCompleted, Is.False, "The save does not wait for the other client.");
            transaction.Commit();

            Assert.That(task.Wait(TimeSpan.FromSeconds(40)), Is.True);
            Assert.That(Owners(), Is.EqualTo(new[] { "ours" }), $"round {round}");
        }
    }

    [Test]
    public void ASaveIsDoneAgainAfterADeadlock()
    {
        Save("kept", 20);
        using IDatabaseConnector other = Connect(_database);
        // The server ends the transaction that has changed less, which has to be ours.
        Execute(_database, "CREATE TABLE ballast (n INT)");
        using DbTransaction transaction = other.DbConnection().BeginTransaction();
        Execute(other, transaction, "INSERT INTO ballast SELECT 1 FROM information_schema.columns LIMIT 2000");
        Execute(other, transaction, "UPDATE tblUpdate SET LastUpdate = NOW()");
        int messages = DeadlockMessages();

        Task task = Task.Run(() => Save("ours", 2));
        WaitForOurLock(task);
        Thread.Sleep(2000); // Until it has replaced the list and waits for tblUpdate.
        Execute(other, transaction, "UPDATE tblCons SET Description = 'other'");
        transaction.Commit();

        Assert.That(task.Wait(TimeSpan.FromSeconds(40)), Is.True);
        Assert.That(DeadlockMessages(), Is.GreaterThan(messages), "There was no deadlock, or the other client was its victim.");
        Assert.That(Owners(), Is.EqualTo(new[] { "ours" }));
        Assert.That(Count("tblCons"), Is.EqualTo(2));
    }

    [Test]
    public void ASaveThatGetsNoLockSaysSoAndChangesNothing()
    {
        Save("kept", 2);
        TimeSpan timeout = ConnectionListLock.Timeout;
        ConnectionListLock.Timeout = TimeSpan.FromSeconds(1);
        try
        {
            using IDatabaseConnector other = Connect(_database);
            using (DbTransaction transaction = other.DbConnection().BeginTransaction())
            {
                Execute(other, transaction, "UPDATE tblCons SET Description = 'other'");
                Assert.Throws<TimeoutException>(() => Save("lost", 2));
            }

            using (ConnectionListLock.Acquire(other, timeout))
                Assert.Throws<TimeoutException>(() => Save("lost", 2));

            Assert.That(Owners(), Is.EqualTo(new[] { "kept" }));
            Save("later", 2);
            Assert.That(Owners(), Is.EqualTo(new[] { "later" }));
        }
        finally
        {
            ConnectionListLock.Timeout = timeout;
        }
    }

    private void WaitForOurLock(Task save)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (Convert.ToInt64(Execute(_database, $"SELECT COALESCE(IS_USED_LOCK({ConnectionListLock.MySqlLockName}), 0)")) == 0)
        {
            Assert.That(save.IsFaulted, Is.False, () => save.Exception!.ToString());
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)), "The save does not take its lock.");
            Thread.Sleep(20);
        }
    }

    private static int DeadlockMessages() => Runtime.MessageCollector.Messages.Count(message => message.Text.Contains("after a deadlock"));

    private void DropNewestColumns()
    {
        string[] columns =
        [
            "Color", "TabColor", "ConnectionFrameColor", "VaultOpenbaoMount", "VaultOpenbaoRole", "VaultOpenbaoSecretEngine", "UseRedirectionServerName",
            "RDGatewayAccessToken", "RDGatewayExternalCredentialProvider", "RDGatewayUserViaAPI", "NetworkConnectionType", "EnvironmentTags", "VNCRedirectClipboard",
            "InheritColor", "InheritTabColor", "InheritConnectionFrameColor", "InheritUseRedirectionServerName", "InheritRDGatewayAccessToken",
            "InheritNetworkConnectionType", "InheritEnvironmentTags", "InheritVNCRedirectClipboard",
            "UserFields", "InheritUserFields", "UseEntraSso", "InheritUseEntraSso"
        ];
        Execute(_database, "ALTER TABLE tblCons " + string.Join(", ", columns.Select(column => $"DROP COLUMN {column}")));
    }

    private static void Save(string owner, int count) => Save(Enumerable.Range(0, count).Select(i =>
    {
        ConnectionInfo connection = new() { Name = $"{owner} {i}", Hostname = "host.example" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }).ToArray());

    private static void Save(params ConnectionInfo[] connections)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        foreach (ConnectionInfo connection in connections) root.AddChild(connection);

        ConnectionTreeModel tree = new();
        tree.AddRootNode(root);
        new SqlConnectionsSaver(new SaveFilter(), new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")).Save(tree);
    }

    private static List<string> Load() => LoadConnections().Select(connection => connection.Name).ToList();

    private static List<ConnectionInfo> LoadConnections() =>
        new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")).Load()
            .RootNodes.OfType<RootNodeInfo>().First().GetRecursiveChildList().ToList();

    private List<string> Owners()
    {
        using IDatabaseConnector connector = Connect(_database);
        using DbCommand command = connector.DbCommand("SELECT Name FROM tblCons");
        using DbDataReader reader = command.ExecuteReader();
        DataTable table = new();
        table.Load(reader);
        return table.Rows.Cast<DataRow>().Select(row => ((string)row[0]).Split(' ')[0]).Distinct().ToList();
    }

    private long Count(string table) => Convert.ToInt64(Execute(_database, $"SELECT COUNT(*) FROM {table}"));

    private static object Execute(string database, string sql)
    {
        using IDatabaseConnector connector = Connect(database);
        return Execute(connector, null, sql);
    }

    private static object Execute(IDatabaseConnector connector, DbTransaction transaction, string sql)
    {
        using DbCommand command = connector.DbCommand(sql);
        command.Transaction = transaction;
        return command.ExecuteScalar();
    }

    private static IDatabaseConnector Connect(string database)
    {
        MySqlDatabaseConnector connector = new(Server, database, "root", "", trustServerCertificate: true);
        connector.Connect();
        return connector;
    }
}
