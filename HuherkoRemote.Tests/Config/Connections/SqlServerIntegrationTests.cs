using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Connections.Multiuser;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>
/// Saves and loads connections on a real Microsoft SQL Server, through the same settings, loader and
/// saver as the application. The server is the one in HUHERKO_TEST_SQLSERVER, signed in to with Windows
/// authentication; the tests create databases of their own there and drop them. Without the variable they
/// are ignored. The validation workflow sets it and fails when they did not run.
/// </summary>
[TestFixtureSource(typeof(SqlServerTestDrivers), nameof(SqlServerTestDrivers.Installed))]
[NonParallelizable]
[Category("SqlServer")]
public partial class SqlServerIntegrationTests(string driver)
{
    private const string Polish = "Zażółć gęślą jaźń ŁÓDŹ";
    private static readonly string Server = Environment.GetEnvironmentVariable("HUHERKO_TEST_SQLSERVER") ?? "";

    private static readonly string[] SettingNames =
        ["SQLServerType", "SQLHost", "SQLDatabaseName", "SQLUser", "SQLPass", "SQLReadOnly", "SQLTrustServerCertificate",
         "SQLConnectTimeout", "SQLCommandTimeout", "SQLPacketSize", "SQLNetworkProtocol", "SQLEncryption", "SQLMultipleActiveResultSets",
         "SQLAlwaysEncrypted", "SQLSecureEnclaves", "SQLAttestationProtocol", "SQLAttestationUrl"];

    private readonly Dictionary<string, object> _settings = [];
    private readonly List<string> _logins = [];
    private MemoryDataProvider _localProperties;
    private DateTime _lastSqlUpdate;
    private string _database;
    private IDisposable _driver;

    [SetUp]
    public void Setup()
    {
        if (Server.Length == 0)
            Assert.Ignore("HUHERKO_TEST_SQLSERVER does not name a SQL Server.");

        _driver = SqlServerTestDrivers.Use(driver);
        foreach (string name in SettingNames)
            _settings[name] = OptionsDBsPage.Default[name];
        _lastSqlUpdate = Runtime.ConnectionsService.LastSqlUpdate;
        _localProperties = new MemoryDataProvider();
        CreateDatabase("Polish_CI_AS");
    }

    [TearDown]
    public void Teardown()
    {
        if (_settings.Count == 0)
            return;

        DropDatabase();
        foreach (string login in _logins)
            Execute("master", $"DROP LOGIN [{login}]");
        _logins.Clear();
        foreach (string name in SettingNames)
            OptionsDBsPage.Default[name] = _settings[name];
        _settings.Clear();
        Runtime.ConnectionsService.LastSqlUpdate = _lastSqlUpdate;
        _driver.Dispose();
    }

    [Test]
    public void AnEmptyDatabaseGetsTheSchemaOnTheFirstLoad()
    {
        ConnectionTreeModel tree = Load();

        Assert.Multiple(() =>
        {
            Assert.That(ConnectionsOf(tree), Is.Empty);
            Assert.That(Query("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
            Assert.That(Query("SELECT COUNT(*) FROM sys.tables WHERE name IN ('tblCons', 'tblRoot', 'tblUpdate')"), Is.EqualTo(3));
        });
    }

    // ConnectionInfoSamples sets everything that a connection has, so a new property without a column fails here.
    [Test]
    public void EverySavedPropertyIsLoadedAgain()
    {
        ConnectionInfo saved = ConnectionInfoSamples.WithEveryProperty(Polish);
        ConnectionInfo inheriting = ConnectionInfoSamples.WithEveryInheritance();
        ConnectionInfo plain = Connection("plain");

        Save(Tree(saved, inheriting, plain));
        Dictionary<string, ConnectionInfo> loaded = ConnectionsOf(Load()).ToDictionary(c => c.ConstantID);

        Assert.Multiple(() =>
        {
            ConnectionInfoSamples.AssertSameProperties(saved, loaded[saved.ConstantID]);
            ConnectionInfoSamples.AssertSameProperties(plain, loaded[plain.ConstantID]);
            ConnectionInfoSamples.AssertSameInheritance(saved, loaded[saved.ConstantID]);
            ConnectionInfoSamples.AssertSameInheritance(inheriting, loaded[inheriting.ConstantID]);
            Assert.That(Query("SELECT CAST(RDGatewayAccessToken AS varchar(4000)) FROM tblCons WHERE RDGatewayAccessToken <> ''"), Does.Not.Contain(saved.RDGatewayAccessToken));
        });
    }

    // Made by the scripts and programs that were released, see OldSchema.
    [TestCaseSource(typeof(OldSchema), nameof(OldSchema.Names), new object[] { "mssql" })]
    public void TablesOfAReleasedVersionAreUpgradedWithTheirConnections(string schema)
    {
        using (IDatabaseConnector connector = Admin(_database))
            OldSchema.Create(connector, schema);
        int before = Runtime.MessageCollector.Messages.Count();

        ConnectionInfo loaded = ConnectionsOf(Load()).Single();

        Assert.That(Runtime.MessageCollector.Messages.Skip(before).Where(message => message.Class == HuherkoRemote.Messages.MessageClass.ErrorMsg).Select(message => message.Text), Is.Empty);
        Assert.That(Query("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        Assert.That((loaded.Name, loaded.Hostname, loaded.Domain), Is.EqualTo(("old", "host.example", "FIRMA")));
        Assert.That(loaded.Password, Is.EqualTo("made-up password"));
        Assert.That(loaded.RedirectDiskDrives, Is.EqualTo(HuherkoRemote.Connection.Protocol.RDP.RDPDiskDrives.Local));
        Assert.That(loaded.RenderingEngine, Is.EqualTo(HuherkoRemote.Connection.Protocol.Http.HTTPBase.RenderingEngine.EdgeChromium));

        ConnectionInfo saved = ConnectionInfoSamples.WithEveryProperty("value");
        Save(Tree(saved));
        ConnectionInfoSamples.AssertSameProperties(saved, ConnectionsOf(Load()).Single());
    }

    // So does a client for 3.3 with the current version.
    [Test]
    public void ADatabaseOfALaterVersionIsLoadedButNotChanged()
    {
        Save(Tree(Connection("kept 1")));
        Execute(_database, "UPDATE tblRoot SET ConfVersion = '99.0'");

        Assert.That(ConnectionsOf(Load()).Single().Name, Is.EqualTo("kept 1"));
        Save(Tree(Connection("lost 1")));

        Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "kept" }));
        Assert.That(Query("SELECT ConfVersion FROM tblRoot"), Is.EqualTo("99.0"));
    }

    [Test]
    public void FoldersOrderAndChangesAreKept()
    {
        ContainerInfo folder = new() { Name = "Folder ąę" };
        ConnectionInfo first = Connection("first");
        ConnectionInfo second = Connection("second");
        folder.AddChild(first);
        folder.AddChild(second);
        Save(Tree(folder, Connection("third")));

        ConnectionTreeModel tree = Load();
        ContainerInfo loadedFolder = ConnectionsOf(tree).OfType<ContainerInfo>().Single();
        Assert.That(ConnectionsOf(tree).Select(c => c.Name), Is.EqualTo(new[] { "Folder ąę", "first", "second", "third" }));

        // change one, remove one, add one
        loadedFolder.Children[0].Hostname = "changed.example";
        loadedFolder.RemoveChild(loadedFolder.Children[1]);
        loadedFolder.AddChild(Connection("fourth"));
        Save(tree);

        ConnectionTreeModel again = Load();
        Assert.Multiple(() =>
        {
            Assert.That(ConnectionsOf(again).Select(c => c.Name), Is.EqualTo(new[] { "Folder ąę", "first", "fourth", "third" }));
            Assert.That(ConnectionsOf(again).Single(c => c.Name == "first").Hostname, Is.EqualTo("changed.example"));
            Assert.That(ConnectionsOf(again).Single(c => c.Name == "fourth").Parent.Name, Is.EqualTo("Folder ąę"));
        });
    }

    [TestCase(1)]
    [TestCase(4000)]
    [TestCase(4001)]
    [TestCase(8001)]
    [TestCase(100_000)]
    public void PluginDataOfAnyLengthIsKept(int length)
    {
        ConnectionInfo connection = Connection("plugin");
        connection.ReplacePluginProperties([new("key", new string('ż', length))]);
        Save(Tree(connection));

        // as a new row and as a change of an existing one
        ConnectionTreeModel tree = Load();
        ConnectionInfo loaded = ConnectionsOf(tree).Single();
        Assert.That(loaded.PluginProperties["key"] == new string('ż', length), Is.True);
        loaded.ReplacePluginProperties([new("key", new string('ą', length + 1))]);
        Save(tree);

        Assert.That(ConnectionsOf(Load()).Single().PluginProperties["key"] == new string('ą', length + 1), Is.True);
    }

    // NULL: saved by a version without the option, which always shared the clipboard.
    [Test]
    public void TheClipboardOfVncIsStillSharedByConnectionsSavedBeforeTheOption()
    {
        ConnectionInfo off = Connection("off");
        ConnectionInfo on = Connection("on");
        on.VNCRedirectClipboard = true;
        Save(Tree(off, on, Connection("earlier")));
        Execute(_database, "UPDATE tblCons SET VNCRedirectClipboard = NULL, InheritVNCRedirectClipboard = NULL WHERE Name = 'earlier'");

        Assert.That(ConnectionsOf(Load()).Select(connection => (connection.Name, connection.VNCRedirectClipboard, connection.Inheritance.VNCRedirectClipboard)),
                    Is.EquivalentTo(new[] { ("off", false, false), ("on", true, false), ("earlier", true, false) }));
    }

    [Test]
    public void NullsInTheTableAreKeptUntilTheConnectionIsSaved()
    {
        Save(Tree(Connection("nulls")));
        Execute(_database, "UPDATE tblCons SET RdpVersion = NULL, TerminalBackend = NULL, PluginData = NULL, EC2Region = NULL, InheritUseVmId = 0");

        ConnectionTreeModel tree = Load();
        Assert.That(ConnectionsOf(tree).Single().Name, Is.EqualTo("nulls"));
        ConnectionsOf(tree).Single().Description = "changed";
        Save(tree);

        Assert.Multiple(() =>
        {
            Assert.That(Query("SELECT Description FROM tblCons"), Is.EqualTo("changed"));
            Assert.That(Query("SELECT PluginData FROM tblCons"), Is.EqualTo(""));
            Assert.That(Query("SELECT RdpVersion FROM tblCons"), Is.Not.EqualTo(DBNull.Value));
        });
    }

    [Test]
    public void AValueThatIsTooLongIsRefusedAndNothingIsLost()
    {
        Save(Tree(Connection("kept")));
        ConnectionTreeModel tree = Load();
        ConnectionsOf(tree).Single().Name = new string('x', 129);
        ConnectionTreeModel fresh = Tree(Connection("other"), Connection(new string('x', 129)));

        Exception changed = Assert.Catch(() => Save(tree));
        Exception inserted = Assert.Catch(() => Save(fresh));
        TestContext.Out.WriteLine($"changed: {changed.GetType()}: {changed.Message}");
        TestContext.Out.WriteLine($"inserted: {inserted.GetType()}: {inserted.Message}");

        Assert.That(ConnectionsOf(Load()).Single().Name, Is.EqualTo("kept"));
    }

    // The columns are varchar, so a character outside the code page of the database was never kept.
    [Test]
    public void ACharacterTheDatabaseCannotStoreIsReplacedAsBefore()
    {
        DropDatabase();
        CreateDatabase("SQL_Latin1_General_CP1_CI_AS");
        ConnectionInfo connection = Connection(Polish);
        connection.Description = "é ü € 日本";
        Save(Tree(connection));

        ConnectionInfo loaded = ConnectionsOf(Load()).Single();
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Name, Is.EqualTo("Zazólc gesla jazn LÓDZ"));
            Assert.That(loaded.Description, Is.EqualTo("é ü € ??"));
        });
    }

    [Test]
    public void APasswordProtectedDatabaseIsMarkedAndKeepsItsPasswords()
    {
        ConnectionInfo connection = Connection("protected");
        connection.Password = "hasło;{}='\"";
        ConnectionTreeModel tree = Tree(connection);
        tree.RootNodes.OfType<RootNodeInfo>().Single().PasswordString = "Główne hasło";
        tree.RootNodes.OfType<RootNodeInfo>().Single().Password = true;
        Save(tree);

        SqlConnectionListMetaData metaData;
        DataTable table;
        using (IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings())
        {
            metaData = new SqlDatabaseMetaDataRetriever().GetDatabaseMetaData(connector);
            table = new SqlDataProvider(connector).Load();
        }

        using System.Security.SecureString key = SqlConnectionsLoader
            .GetDecryptionKey(metaData, () => "Główne hasło".ConvertToSecureString()).Single();
        ConnectionTreeModel loaded = new DataTableDeserializer(SqlCryptographyProvider.For(metaData), key).Deserialize(table);

        Assert.Multiple(() =>
        {
            Assert.That(ConnectionsOf(loaded).Single().Password == "hasło;{}='\"", Is.True);
            Assert.That((string)table.Rows[0]["Password"], Does.Not.Contain("hasło"));
        });
    }

    [Test]
    public void AReadOnlyConnectionLoadsAndNeverWrites()
    {
        Save(Tree(Connection("original")));
        OptionsDBsPage.Default.SQLReadOnly = true;

        ConnectionTreeModel tree = Load();
        Assert.That(ConnectionsOf(tree).Single().Name, Is.EqualTo("original"));
        ConnectionsOf(tree).Single().Name = "changed";
        Save(tree);

        Assert.That(Query("SELECT Name FROM tblCons"), Is.EqualTo("original"));
    }

    // Each step only knows the columns of its own version, so a row has to survive all of them.
    [TestCase("3.3.2")]
    [TestCase("3.3")]
    [TestCase("3.2")]
    [TestCase("3.1")]
    [TestCase("3.0")]
    [TestCase("2.9")]
    [TestCase("2.8")]
    public void AnOlderSchemaIsUpgradedWithItsConnections(string version)
    {
        ConnectionInfo connection = PolishConnection();
        Save(Tree(connection));
        string current = Columns();
        Downgrade(version);
        Assert.That(Columns(), Is.Not.EqualTo(current));

        using (IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings())
        {
            SqlConnectionListMetaData metaData = new SqlDatabaseMetaDataRetriever().GetDatabaseMetaData(connector);
            Assert.That(metaData.ConfVersion, Is.EqualTo(new Version(version)));
            int before = Runtime.MessageCollector.Messages.Count();
            bool upgraded = new SqlDatabaseVersionVerifier(connector).VerifyDatabaseVersion(metaData.ConfVersion);
            foreach (HuherkoRemote.Messages.IMessage message in Runtime.MessageCollector.Messages.Skip(before))
                TestContext.Out.WriteLine($"{message.Class}: {message.Text}");
            Assert.That(upgraded, Is.True);
        }

        Assert.That(Query("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        Assert.That(Columns(), Is.EqualTo(current));
        ConnectionTreeModel tree = Load();
        Assert.That(ConnectionsOf(tree).Single().Name, Is.EqualTo(connection.Name));
        Assert.That(ConnectionsOf(tree).Single().Password == connection.Password, Is.True);
        ConnectionsOf(tree).Single().Description = "after the upgrade";
        Save(tree);
        Assert.That(ConnectionsOf(Load()).Single().Description, Is.EqualTo("after the upgrade"));
    }

    [Test]
    public void FirstStartsAtTheSameTimeMakeOneDatabase()
    {
        for (int round = 0; round < 5; round++)
        {
            Task[] clients = Enumerable.Range(0, 6).Select(user => Task.Run(() =>
            {
                if (user < 2)
                    new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), new MemoryDataProvider()).Load();
                else
                    Save(Tree(Enumerable.Range(0, 20).Select(i => Connection($"user {user} {i}")).ToArray()), new MemoryDataProvider());
            })).ToArray();
            Task.WaitAll(clients);

            Assert.That(OwnersOfTheConnections(), Has.Count.EqualTo(1), $"round {round}");
            Assert.That(Query("SELECT COUNT(*) FROM tblCons"), Is.EqualTo(20), $"round {round}");
            Assert.That(Query("SELECT COUNT(*) FROM tblRoot"), Is.EqualTo(1), $"round {round}");
            Execute(_database, "DROP TABLE tblCons, tblRoot, tblUpdate");
        }
    }

    [Test]
    public void ConnectionsWithoutTheRootTableAreNeverDeleted()
    {
        Save(Tree(Connection("kept 1")));
        Execute(_database, "DROP TABLE tblRoot");

        Assert.Throws<InvalidOperationException>(() => Load());
        Assert.Throws<InvalidOperationException>(() => Save(Tree(Connection("lost 1"))));

        Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "kept" }));
        Assert.That(Query("SELECT COUNT(*) FROM sys.tables WHERE name = 'tblRoot'"), Is.EqualTo(0));
    }

    // The server hides the table from such a user, as if it did not exist.
    [Test]
    public void AUserWithoutPermissionForTheRootTableDeletesNothing()
    {
        Save(Tree(Connection("kept 1")));
        CreateLogin("restricted", "Simple-Passw0rd");
        Execute(_database, "DENY SELECT, INSERT, UPDATE, DELETE, REFERENCES, ALTER, CONTROL, VIEW DEFINITION ON tblRoot TO [restricted]");
        OptionsDBsPage.Default.SQLUser = "restricted";
        OptionsDBsPage.Default.SQLPass = OptionPasswords.Protect("Simple-Passw0rd");

        Assert.Catch<Exception>(() => Load());
        Assert.Catch<Exception>(() => Save(Tree(Connection("lost 1"))));

        Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "kept" }));
        Assert.That(Query("SELECT COUNT(*) FROM tblRoot"), Is.EqualTo(1));
    }

    [Test]
    public void ConnectionsWithoutTheRootRowAreOnlyReplacedByASave()
    {
        Save(Tree(Connection("kept 1")));
        Execute(_database, "DELETE FROM tblRoot");

        Assert.Throws<InvalidOperationException>(() => Load());
        Assert.That(Query("SELECT COUNT(*) FROM tblRoot"), Is.EqualTo(0));
        Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "kept" }));

        Save(Tree(Connection("later 1")));
        Assert.That(ConnectionsOf(Load()).Single().Name, Is.EqualTo("later 1"));
    }

    [Test]
    public void AFirstStartKeepsTheRootRowOfAnotherClient()
    {
        ConnectionTreeModel tree = Tree();
        tree.RootNodes.OfType<RootNodeInfo>().Single().PasswordString = "secret";
        tree.RootNodes.OfType<RootNodeInfo>().Single().Password = true;
        Save(tree);
        object marker = Query("SELECT Protected FROM tblRoot");

        // As a client does that found no row just before the save.
        using (IDatabaseConnector connector = Admin(_database))
            new SqlDatabaseMetaDataRetriever().WriteFirstMetaData(connector);

        Assert.That(Query("SELECT Protected FROM tblRoot"), Is.EqualTo(marker));
    }

    [Test]
    public void AnInterruptedCreationIsCompleted()
    {
        Load();
        string columns = Columns();
        Execute(_database, "DROP TABLE tblRoot, tblUpdate");

        Save(Tree(Connection("first 1")));

        Assert.That(ConnectionsOf(Load()).Single().Name, Is.EqualTo("first 1"));
        Assert.That(Columns(), Is.EqualTo(columns));
    }

    // Without the lock, the second client adds the same columns again or sets the version back.
    [Test]
    public void UpgradesAtTheSameTimeHappenOnce()
    {
        Save(Tree(Connection("kept 1")));
        string columns = Columns();
        Downgrade("2.8");
        int before = Runtime.MessageCollector.Messages.Count();

        Task<ConnectionTreeModel>[] clients = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), new MemoryDataProvider()).Load())).ToArray();
        Task.WaitAll(clients);

        Assert.That(clients.Select(client => ConnectionsOf(client.Result).Single().Name), Is.All.EqualTo("kept 1"));
        Assert.That(Runtime.MessageCollector.Messages.Skip(before).Where(message => message.Class == HuherkoRemote.Messages.MessageClass.ErrorMsg), Is.Empty);
        Assert.That(Query("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        Assert.That(Columns(), Is.EqualTo(columns));
    }

    // The first statement succeeds: an error behind it must neither be missed nor leave half an upgrade.
    [Test]
    public void AFailingUpgradeIsReportedAndRolledBack()
    {
        Save(Tree(Connection("kept")));
        string columns = Columns();
        using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        connector.Connect();

        DbException ex = Assert.Catch<DbException>(() => SqlVersionUpgradeExecutor.Upgrade(connector, new Version(9, 9),
            "ALTER TABLE tblCons ADD NewColumn int NULL; UPDATE tblRoot SET Name = 'x'; ALTER TABLE tblNoSuchTable ADD Other int NULL;", ""));

        Assert.Multiple(() =>
        {
            Assert.That(ex.Message, Does.Contain("tblNoSuchTable"));
            Assert.That(Columns(), Is.EqualTo(columns));
            Assert.That(Query("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        });
    }

    [Test]
    public void AChangeOfAnotherUserIsNoticedOnce()
    {
        Save(Tree(Connection("original")));
        Runtime.ConnectionsService.LastSqlUpdate = DateTime.Now.ToUniversalTime();
        using SqlConnectionsUpdateChecker checker = new();

        Assert.That(checker.IsUpdateAvailable(), Is.False);
        System.Threading.Thread.Sleep(1100);
        Save(Tree(Connection("other user")));
        Assert.That(checker.IsUpdateAvailable(), Is.True);
        Runtime.ConnectionsService.LastSqlUpdate = DateTime.Now.ToUniversalTime();
        Assert.That(checker.IsUpdateAvailable(), Is.False);
    }

    // Both loaded the same state; each has changed another connection.
    [Test]
    public void ChangesOfTwoUsersInDifferentConnectionsAreBothKept()
    {
        Save(Tree(Connection("a"), Connection("b")));
        using IDatabaseConnector one = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        using IDatabaseConnector two = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        SqlDataProvider first = new(one);
        SqlDataProvider second = new(two);
        DataTable tableOne = first.Load();
        DataTable tableTwo = second.Load();
        tableOne.Rows[0]["Description"] = "from one";
        tableTwo.Rows[1]["Description"] = "from two";
        // the same connection, but another property of it
        tableTwo.Rows[0]["Hostname"] = "from-two";

        foreach (DataTable table in new[] { tableOne, tableTwo })
            table.PrimaryKey = [table.Columns["ConstantID"]];
        first.Save(tableOne);
        second.Save(tableTwo);

        Assert.Multiple(() =>
        {
            Assert.That(Query("SELECT Description FROM tblCons WHERE Name = 'a'"), Is.EqualTo("from one"));
            Assert.That(Query("SELECT Hostname FROM tblCons WHERE Name = 'a'"), Is.EqualTo("from-two"));
            Assert.That(Query("SELECT Description FROM tblCons WHERE Name = 'b'"), Is.EqualTo("from two"));
        });
    }

    [Test]
    public void AConnectionDeletedByAnotherUserIsReportedAndNothingElseOfTheSaveIsWritten()
    {
        Save(Tree(Connection("a"), Connection("b")));
        using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        SqlDataProvider provider = new(connector);
        DataTable table = provider.Load();
        Execute(_database, "DELETE FROM tblCons WHERE Name = 'b'");
        table.Rows[0]["Description"] = "changed";
        table.Rows[1]["Description"] = "changed";

        Assert.Catch<DBConcurrencyException>(() => provider.Save(table));
        connector.Disconnect();

        Assert.That(Query("SELECT Description FROM tblCons WHERE Name = 'a'"), Is.Not.EqualTo("changed"));
    }

    [Test]
    public void SavesAtTheSameTimeLeaveOneCompleteList()
    {
        Save(Tree(Enumerable.Range(0, 20).Select(i => Connection($"start {i}")).ToArray()));
        List<string> failures = [];

        Task.WaitAll(Enumerable.Range(0, 4).Select(user => Task.Run(() =>
        {
            try
            {
                Save(Tree(Enumerable.Range(0, 20).Select(i => Connection($"user {user} {i}")).ToArray()), new MemoryDataProvider());
            }
            catch (Exception ex)
            {
                lock (failures) failures.Add($"{ex.GetType().Name}: {ex.Message}");
            }
        })).ToArray());

        foreach (string failure in failures)
            TestContext.Out.WriteLine(failure);
        Assert.That(failures, Has.Count.LessThan(4));
        // no save is written in part: every list that got through has all of its connections
        DataTable names = Table("SELECT Name FROM tblCons");
        Assert.That(names.Rows.Cast<DataRow>().GroupBy(row => ((string)row[0]).Split(' ')[1]).Select(group => group.Count()), Is.All.EqualTo(20));
    }

    [Test]
    public void SavesAtTheSameTimeLeaveTheListOfOneOfThem()
    {
        Save(Tree(Connection("start 0")));
        for (int round = 0; round < 10; round++)
        {
            Task.WaitAll(Enumerable.Range(0, 4).Select(user => Task.Run(() =>
                Save(Tree(Enumerable.Range(0, 20).Select(i => Connection($"user {user} {i}")).ToArray()), new MemoryDataProvider()))).ToArray());

            Assert.That(OwnersOfTheConnections(), Has.Count.EqualTo(1), $"round {round}");
            Assert.That(Query("SELECT COUNT(*) FROM tblCons"), Is.EqualTo(20), $"round {round}");
            Assert.That(Query("SELECT COUNT(*) FROM tblRoot"), Is.EqualTo(1), $"round {round}");
            Assert.That(Query("SELECT COUNT(*) FROM tblUpdate"), Is.EqualTo(1), $"round {round}");
        }
    }

    // An earlier version moves rows to a place that a reader has already passed, which used to leave them in the table.
    [Test]
    public void ASaveReplacesAllRowsOfAnEarlierVersionThatIsStillSaving()
    {
        WhileAnEarlierVersionSaves(() => Save(Tree(Connection("ours 1"), Connection("ours 2"))));

        Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "ours" }));
    }

    [Test]
    public void ALoadGetsAllRowsOfAnEarlierVersionThatIsStillSaving()
    {
        ConnectionTreeModel loaded = null;

        WhileAnEarlierVersionSaves(() => loaded = Load());

        Assert.That(ConnectionsOf(loaded), Has.Count.EqualTo(20));
    }

    // Shows that the two tests above really stage the race: this is how the list was read before.
    [Test]
    public void AReadWithoutTheLockMissesRowsOfAnEarlierVersionThatIsStillSaving()
    {
        int rows = 0;

        WhileAnEarlierVersionSaves(() => rows = Table("SELECT * FROM tblCons ORDER BY PositionID").Rows.Count);

        Assert.That(rows, Is.LessThan(20));
    }

    [Test]
    public void ASaveIsDoneAgainAfterADeadlock()
    {
        Save(Tree(Connection("kept 1")));
        using IDatabaseConnector other = Admin(_database);
        int messages = DeadlockMessages();
        using (DbTransaction transaction = other.DbConnection().BeginTransaction())
        {
            // so that the server ends our transaction
            Execute(other, transaction, "SET DEADLOCK_PRIORITY HIGH");
            Execute(other, transaction, "UPDATE tblUpdate SET LastUpdate = GETUTCDATE()");
            Task task = Task.Run(() => Save(Tree(Connection("ours 1"), Connection("ours 2"))));
            WaitUntilBlocked(task);
            Execute(other, transaction, "UPDATE tblCons SET Description = 'other'");
            transaction.Commit();
            Assert.That(task.Wait(TimeSpan.FromSeconds(40)), Is.True);
        }

        Assert.That(DeadlockMessages(), Is.GreaterThan(messages), "There was no deadlock, or the other client was its victim.");
        Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "ours" }));
        Assert.That(Query("SELECT COUNT(*) FROM tblCons"), Is.EqualTo(2));
        Assert.That(Query("SELECT COUNT(*) FROM tblRoot"), Is.EqualTo(1));
    }

    [Test]
    public void ALoadIsDoneAgainAfterADeadlock()
    {
        Save(Tree(Connection("kept 1")));
        int attempts = 0;

        int result = ConnectionListLock.RetryAfterDeadlock(() =>
        {
            attempts++;
            if (attempts > 1) return attempts;
            // The error of the server, made in the way of ASaveIsDoneAgainAfterADeadlock but with the reader in a transaction
            using IDatabaseConnector reader = Admin(_database);
            using IDatabaseConnector other = Admin(_database);
            using DbTransaction reading = reader.DbConnection().BeginTransaction(System.Data.IsolationLevel.Serializable);
            using DbTransaction writing = other.DbConnection().BeginTransaction();
            Execute(other, writing, "SET DEADLOCK_PRIORITY HIGH");
            Execute(other, writing, "UPDATE tblUpdate SET LastUpdate = GETUTCDATE()");
            Execute(reader, reading, "UPDATE tblCons SET Description = 'read'");
            Task blocked = Task.Run(() => Execute(other, writing, "UPDATE tblCons SET Description = 'other'"));
            WaitUntilBlocked(blocked);
            try
            {
                Execute(reader, reading, "UPDATE tblUpdate SET LastUpdate = GETUTCDATE()");
            }
            finally
            {
                blocked.Wait(TimeSpan.FromSeconds(20));
            }

            return attempts;
        });

        Assert.That(result, Is.EqualTo(2));
    }

    [Test]
    public void ASaveThatGetsNoLockSaysSoAndChangesNothing()
    {
        Save(Tree(Connection("kept 1")));
        object root = Query("SELECT Protected FROM tblRoot");
        TimeSpan timeout = ConnectionListLock.Timeout;
        ConnectionListLock.Timeout = TimeSpan.FromSeconds(1);
        try
        {
            using IDatabaseConnector other = Admin(_database);
            using (DbTransaction transaction = other.DbConnection().BeginTransaction())
            {
                Execute(other, transaction, "UPDATE tblCons SET Description = 'other'");

                TimeoutException error = Assert.Throws<TimeoutException>(() => Save(Tree(Connection("lost 1"))));
                Assert.That(error.Message, Is.EqualTo(HuherkoRemote.Resources.Language.Language.ErrorConnectionListLocked));
            }

            Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "kept" }));
            Assert.That(Query("SELECT Protected FROM tblRoot"), Is.EqualTo(root));

            // The lock is free again, also on the connection that failed.
            Save(Tree(Connection("later 1")));
            Assert.That(OwnersOfTheConnections(), Is.EqualTo(new[] { "later" }));
        }
        finally
        {
            ConnectionListLock.Timeout = timeout;
        }
    }

    /// <summary>
    /// Runs the action while another client is in the middle of its transaction. The client does not know about our lock. It
    /// holds a row in the middle, so that a reader that goes from row to row stops there, and then puts the later ones before
    /// those that the reader has seen already.
    /// </summary>
    private void WhileAnEarlierVersionSaves(Action action)
    {
        Save(Tree(Enumerable.Range(0, 20).Select(i => Connection($"earlier {i}")).ToArray()));
        using IDatabaseConnector other = Admin(_database);
        using DbTransaction transaction = other.DbConnection().BeginTransaction();
        Execute(other, transaction, "UPDATE tblCons SET Description = 'held' WHERE ConstantID = (SELECT MAX(ConstantID) FROM (SELECT TOP 10 ConstantID FROM tblCons ORDER BY ConstantID) first)");

        Task task = Task.Run(action);
        WaitUntilBlocked(task);
        Execute(other, transaction, "UPDATE tblCons SET ConstantID = '!' + ConstantID WHERE ConstantID > (SELECT ConstantID FROM tblCons WHERE Description = 'held')");
        transaction.Commit();
        Assert.That(task.Wait(TimeSpan.FromSeconds(40)), Is.True);
    }

    private static int DeadlockMessages() => Runtime.MessageCollector.Messages.Count(message => message.Text.Contains("after a deadlock"));

    // CONVERT: a client that has a weaker lock of the table already waits for a stronger one.
    private void WaitUntilBlocked(Task task)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while ((int)Query($"SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_database_id = DB_ID('{_database}') AND request_status IN ('WAIT', 'CONVERT')") == 0)
        {
            Assert.That(task.IsFaulted, Is.False, () => task.Exception!.ToString());
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)), () => $"The action does not wait for the other client, it is {task.Status}.");
            System.Threading.Thread.Sleep(50);
        }
    }

    private static void Execute(IDatabaseConnector connector, DbTransaction transaction, string sql)
    {
        using DbCommand command = connector.DbCommand(sql);
        command.Transaction = transaction;
        command.ExecuteNonQuery();
    }

    /// <summary>The names of the connections without the number at the end.</summary>
    private List<string> OwnersOfTheConnections() => Table("SELECT Name FROM tblCons").Rows.Cast<DataRow>()
        .Select(row => ((string)row[0])[..((string)row[0]).LastIndexOf(' ')]).Distinct().ToList();

    [Test]
    public void ALargeListIsSavedInReasonableTime()
    {
        ConnectionTreeModel tree = Tree(Enumerable.Range(0, 1500).Select(i => Connection($"connection {i}")).ToArray());
        Stopwatch watch = Stopwatch.StartNew();
        Save(tree);
        TestContext.Out.WriteLine($"insert of 1500: {watch.ElapsedMilliseconds} ms");

        ConnectionTreeModel loaded = Load();
        foreach (ConnectionInfo connection in ConnectionsOf(loaded))
            connection.Description = "changed";
        watch.Restart();
        Save(loaded);
        TestContext.Out.WriteLine($"update of 1500: {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(60)));
        watch.Restart();
        Assert.That(ConnectionsOf(Load()).Count(c => c.Description == "changed"), Is.EqualTo(1500));
        TestContext.Out.WriteLine($"load of 1500: {watch.ElapsedMilliseconds} ms");
    }

    // A value that broke out of its place could turn encryption or the certificate check off.
    [TestCase("simple", "Simple-Passw0rd")]
    [TestCase("semi;colon", "a;b=c;TrustServerCertificate=yes;Encrypt=no")]
    [TestCase("br{ac}e", "{abc}")]
    [TestCase("curly", "}{;}}Trusted_Connection=yes;x={")]
    [TestCase("quotes", "\"'= x")]
    [TestCase("użytkownik", "Zażółć;gęślą=jaźń}")]
    public async Task ASqlServerLoginWithSpecialCharactersWorks(string user, string password)
    {
        CreateLogin(user, password);

        Assert.That(await Test(_database, user, password), Is.EqualTo(ConnectionTestResult.ConnectionSucceded));
        Assert.That(await Test(_database, user, password + "x"), Is.EqualTo(ConnectionTestResult.CredentialsRejected));

        OptionsDBsPage.Default.SQLUser = user;
        OptionsDBsPage.Default.SQLPass = OptionPasswords.Protect(password);
        Save(Tree(Connection("by login")));
        Assert.That(ConnectionsOf(Load()).Single().Name, Is.EqualTo("by login"));
        Assert.That(Runtime.MessageCollector.Messages.Any(message => message.Text.Contains(password)), Is.False);
    }

    [Test]
    public async Task TestConnectionNamesTheReason()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await Test(_database, "", ""), Is.EqualTo(ConnectionTestResult.ConnectionSucceded));
            Assert.That(await Test("no such database", "", ""), Is.EqualTo(ConnectionTestResult.UnknownDatabase));
            Assert.That(await Test(_database, "no_such_login", "x"), Is.EqualTo(ConnectionTestResult.CredentialsRejected));
        });
        Assert.That(await new DatabaseConnectionTester().TestConnectivity("mssql", "tcp:127.0.0.1,1", _database, "", "", true),
            Is.EqualTo(ConnectionTestResult.ServerNotAccessible));
    }

    [Test]
    public async Task WithoutADriverNothingIsChanged()
    {
        Save(Tree(Connection("kept")));
        ConnectionTreeModel tree = Load();
        ConnectionsOf(tree).Single().Name = "changed";
        Func<string, bool> isInstalled = SqlServerOdbcDriver.IsInstalled;
        SqlServerOdbcDriver.IsInstalled = _ => false;
        try
        {
            Assert.Throws<SqlServerOdbcDriverMissingException>(() => Load());
            Assert.Throws<SqlServerOdbcDriverMissingException>(() => Save(tree));
            Assert.That(await Test(_database, "", ""), Is.EqualTo(ConnectionTestResult.OdbcDriverMissing));
            using SqlConnectionsUpdateChecker checker = new();
            Assert.That(checker.IsUpdateAvailable(), Is.False);

            // installed while the application is running
            SqlServerOdbcDriver.IsInstalled = isInstalled;
            Runtime.ConnectionsService.LastSqlUpdate = DateTime.MinValue.ToUniversalTime();
            Assert.That(checker.IsUpdateAvailable(), Is.True);
        }
        finally
        {
            SqlServerOdbcDriver.IsInstalled = isInstalled;
        }

        Assert.Multiple(() =>
        {
            Assert.That(OptionsDBsPage.Default.SQLHost, Is.EqualTo(Server));
            Assert.That(Query("SELECT Name FROM tblCons"), Is.EqualTo("kept"));
        });
    }

    private static Task<ConnectionTestResult> Test(string database, string user, string password) =>
        new DatabaseConnectionTester().TestConnectivity("mssql", Server, database, user, password, true);

    private static ConnectionInfo Connection(string name)
    {
        ConnectionInfo connection = new() { Name = name, Hostname = "host.example" };
        // A new connection takes the default inheritance, which other tests may leave turned on.
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }

    private static ConnectionInfo PolishConnection()
    {
        ConnectionInfo connection = Connection(Polish);
        connection.Description = string.Concat(Enumerable.Repeat("ąćęłńóśźż'\"", 100))[..1024];
        connection.Username = "użytkownik";
        connection.Domain = "domena; {x} ?";
        connection.Password = "Hasło ąę €";
        connection.RDGatewayPassword = "brama ś";
        connection.VNCProxyPassword = "ż";
        connection.UserField = " odstępy z przodu";
        connection.MacAddress = "";
        connection.SSHOptions = new string('ś', 1024);
        connection.Port = 65535;
        return connection;
    }

    private static ConnectionTreeModel Tree(params ConnectionInfo[] children)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        foreach (ConnectionInfo child in children)
            root.AddChild(child);
        ConnectionTreeModel tree = new();
        tree.AddRootNode(root);
        return tree;
    }

    private static List<ConnectionInfo> ConnectionsOf(ConnectionTreeModel tree) =>
        tree.RootNodes.OfType<RootNodeInfo>().First().GetRecursiveChildList().ToList();

    private void Save(ConnectionTreeModel tree) => Save(tree, _localProperties);

    private static void Save(ConnectionTreeModel tree, MemoryDataProvider localProperties) =>
        new SqlConnectionsSaver(new SaveFilter(), new LocalConnectionPropertiesXmlSerializer(), localProperties).Save(tree);

    private ConnectionTreeModel Load() =>
        new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), _localProperties).Load();

    private void CreateDatabase(string collation)
    {
        _database = "HuherkoTest_" + Guid.NewGuid().ToString("N");
        OptionsDBsPage settings = OptionsDBsPage.Default;
        settings.SQLServerType = "mssql";
        settings.SQLHost = Server;
        settings.SQLDatabaseName = _database;
        settings.SQLUser = "";
        settings.SQLPass = "";
        settings.SQLReadOnly = false;
        settings.SQLTrustServerCertificate = true;
        Execute("master", $"CREATE DATABASE [{_database}] COLLATE {collation}");
    }

    private void DropDatabase() =>
        Execute("master", $"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]");

    private void CreateLogin(string user, string password)
    {
        string login = user.Replace("]", "]]");
        Execute("master", $"CREATE LOGIN [{login}] WITH PASSWORD = N'{password.Replace("'", "''")}', CHECK_POLICY = OFF");
        _logins.Add(login);
        Execute(_database, $"CREATE USER [{login}] FOR LOGIN [{login}]; ALTER ROLE db_owner ADD MEMBER [{login}]");
    }

    /// <summary>Takes away what the upgrades after the version add.</summary>
    private void Downgrade(string version)
    {
        (string Version, string[] Added)[] steps =
        [
            ("3.3.3", ["UseEntraSso", "InheritUseEntraSso"]),
            ("3.3.2", ["UserFields", "InheritUserFields"]),
            ("3.3", ["Color", "TabColor", "ConnectionFrameColor", "VaultOpenbaoMount", "VaultOpenbaoRole", "VaultOpenbaoSecretEngine",
                "UseRedirectionServerName", "RDGatewayAccessToken", "RDGatewayExternalCredentialProvider", "RDGatewayUserViaAPI",
                "NetworkConnectionType", "EnvironmentTags", "VNCRedirectClipboard", "InheritColor", "InheritTabColor", "InheritConnectionFrameColor",
                "InheritUseRedirectionServerName", "InheritRDGatewayAccessToken", "InheritNetworkConnectionType", "InheritEnvironmentTags",
                "InheritVNCRedirectClipboard"]),
            ("3.2", ["RedirectWebAuthn", "InheritRedirectWebAuthn"]),
            ("3.1", ["TerminalBackend", "InheritTerminalBackend"]),
            ("3.0", ["PluginData"]),
            ("2.9", ["RedirectDiskDrivesCustom", "InheritRedirectDiskDrivesCustom", "UserViaAPI"]),
            ("2.8", ["InheritUseRestrictedAdmin", "UseRCG", "UseRestrictedAdmin", "InheritUseRCG", "InheritRDGatewayExternalCredentialProvider",
                "InheritRDGatewayUserViaAPI", "InheritExternalCredentialProvider", "InheritUserViaAPI", "EC2Region", "EC2InstanceId",
                "ExternalCredentialProvider", "ExternalAddressProvider"]),
        ];
        foreach ((string Version, string[] Added) step in steps.TakeWhile(s => string.CompareOrdinal(s.Version, version) >= 0))
        {
            foreach (string column in step.Added)
            {
                object constraint = Query($"SELECT MAX(d.name) FROM sys.default_constraints d JOIN sys.columns c ON c.default_object_id = d.object_id WHERE c.object_id = OBJECT_ID('tblCons') AND c.name = '{column}'");
                if (constraint is string name)
                    Execute(_database, $"ALTER TABLE tblCons DROP CONSTRAINT [{name}]");
                Execute(_database, $"ALTER TABLE tblCons DROP COLUMN [{column}]");
            }
        }

        Execute(_database, $"UPDATE tblRoot SET ConfVersion = '{version}'");
    }

    // InheritUseVmId may be NULL in a new table but not in an upgraded one, which makes no difference.
    private string Columns() => string.Join(Environment.NewLine, Table(
            "SELECT column_name, data_type, character_maximum_length, is_nullable FROM information_schema.columns WHERE table_name = 'tblCons' AND column_name <> 'InheritUseVmId' ORDER BY column_name")
        .Rows.Cast<DataRow>().Select(row => string.Join(" ", row.ItemArray)));

    private object Query(string sql) => Table(sql).Rows[0][0];

    private DataTable Table(string sql)
    {
        using IDatabaseConnector connector = Admin(_database);
        using DbCommand command = connector.DbCommand(sql);
        using DbDataReader reader = command.ExecuteReader();
        DataTable table = new();
        table.Load(reader);
        return table;
    }

    private static void Execute(string database, string sql)
    {
        using IDatabaseConnector connector = Admin(database);
        using DbCommand command = connector.DbCommand(sql);
        command.ExecuteNonQuery();
    }

    private static IDatabaseConnector Admin(string database)
    {
        MSSqlDatabaseConnector connector = new(Server, database, "", "", true);
        connector.Connect();
        return connector;
    }

    private sealed class MemoryDataProvider : IDataProvider<string>
    {
        private string _contents = "";
        public string Load() => _contents;
        public void Save(string contents) => _contents = contents;
    }
}
