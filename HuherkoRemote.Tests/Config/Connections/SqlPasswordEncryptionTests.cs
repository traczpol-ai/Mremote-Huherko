using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.Security.MasterPassword;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Dialogs;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

[Category("SqlServer")]
public class SqlServerEncryptionTests : SqlPasswordEncryptionTests
{
    protected override string ServerType => "mssql";
    protected override string Server => Environment.GetEnvironmentVariable("HUHERKO_TEST_SQLSERVER") ?? "";
    protected override string User => "";
    protected override string AdminDatabase => "master";
    protected override string DropDatabase(string name) => $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]";
    protected override string Restore(string connections, string root) => $"""
        UPDATE tblCons SET Password = '', RDGatewayPassword = '', VNCProxyPassword = '', RDGatewayAccessToken = '';
        UPDATE c SET Password = b.Password, RDGatewayPassword = b.RDGatewayPassword, VNCProxyPassword = b.VNCProxyPassword, RDGatewayAccessToken = b.RDGatewayAccessToken
        FROM tblCons c JOIN {connections} b ON b.ConstantID = c.ConstantID;
        UPDATE tblRoot SET Protected = (SELECT Protected FROM {root}), KdfAlgorithm = NULL, KdfIterations = NULL, KdfSalt = NULL, CipherMode = NULL;
        """;
}

[Category("MySql")]
public class MySqlEncryptionTests : SqlPasswordEncryptionTests
{
    protected override string ServerType => "mysql";
    protected override string Server => Environment.GetEnvironmentVariable("HUHERKO_TEST_MYSQL") ?? "";
    protected override string User => "root";
    protected override string AdminDatabase => "mysql";
    protected override string DropDatabase(string name) => $"DROP DATABASE {name}";
    protected override string Restore(string connections, string root) => $"""
        SET SQL_SAFE_UPDATES = 0;
        UPDATE tblCons SET Password = '', RDGatewayPassword = '', VNCProxyPassword = '', RDGatewayAccessToken = '';
        UPDATE tblCons c JOIN {connections} b ON b.ConstantID = c.ConstantID
        SET c.Password = b.Password, c.RDGatewayPassword = b.RDGatewayPassword, c.VNCProxyPassword = b.VNCProxyPassword, c.RDGatewayAccessToken = b.RDGatewayAccessToken;
        UPDATE tblRoot SET Protected = (SELECT Protected FROM {root}), KdfAlgorithm = NULL, KdfIterations = NULL, KdfSalt = NULL, CipherMode = NULL;
        """;
}

/// <summary>
/// The encryption of the passwords in a database, and the change from the earlier one, on real servers. See
/// <see cref="SqlServerIntegrationTests"/> and <see cref="MySqlIntegrationTests"/> for how to run them.
/// </summary>
[NonParallelizable]
public abstract partial class SqlPasswordEncryptionTests
{
    private const string MasterPassword = "Główne hasło";
    private static readonly string[] SettingNames =
        ["SQLServerType", "SQLHost", "SQLDatabaseName", "SQLUser", "SQLPass", "SQLReadOnly", "SQLTrustServerCertificate", "SQLEarlierEncryptionKeptFor", "SQLOldCopyReminders"];

    private readonly Dictionary<string, object> _settings = [];
    private string _database;

    protected abstract string ServerType { get; }
    protected abstract string Server { get; }
    protected abstract string User { get; }
    protected abstract string AdminDatabase { get; }
    protected abstract string DropDatabase(string name);

    /// <summary>The way back in the documentation (sql_configuration.rst).</summary>
    protected abstract string Restore(string connections, string root);

    [SetUp]
    public void SetUp()
    {
        if (Server.Length == 0)
            Assert.Ignore("No server is named for these tests.");

        OptionsDBsPage settings = OptionsDBsPage.Default;
        foreach (string name in SettingNames)
            _settings[name] = settings[name];
        _database = "huherko_encryption_" + Guid.NewGuid().ToString("N");
        settings.SQLServerType = ServerType;
        settings.SQLHost = Server;
        settings.SQLDatabaseName = AdminDatabase;
        settings.SQLUser = User;
        settings.SQLPass = "";
        settings.SQLReadOnly = false;
        settings.SQLTrustServerCertificate = true;
        settings.SQLEarlierEncryptionKeptFor = "";
        settings.SQLOldCopyReminders = "";
        Execute($"CREATE DATABASE {_database}");
        settings.SQLDatabaseName = _database;
    }

    [TearDown]
    public void TearDown()
    {
        if (_settings.Count == 0)
            return;

        SqlEncryptionUpgrade.StepDone = _ => { };
        OptionsDBsPage.Default.SQLDatabaseName = AdminDatabase;
        Execute(DropDatabase(_database));
        foreach (string name in SettingNames)
            OptionsDBsPage.Default[name] = _settings[name];
        _settings.Clear();
    }

    [Test]
    public void ANewListHasTheStrongerEncryptionAtOnce()
    {
        ConnectionInfo connection = Connection("new");
        Save(Tree(null, connection));

        DataRow root = Table("SELECT * FROM tblRoot").Rows[0];
        Assert.That(root["KdfAlgorithm"], Is.EqualTo("Pbkdf2Sha256"));
        Assert.That(root["KdfIterations"], Is.EqualTo(600_000));
        Assert.That(Convert.FromBase64String((string)root["KdfSalt"]), Has.Length.EqualTo(16));
        Assert.That(root["CipherMode"], Is.EqualTo("GCM"));
        Assert.That(StoredSecrets(), Has.Count.EqualTo(4).And.All.StartsWith("v2:"));
        AssertSameSecrets(connection, Load().Single());
    }

    [Test]
    public void APasswordThatDidNotChangeIsNotWrittenAnew()
    {
        Save(Tree(null, Connection("a"), Connection("b")));
        List<string> before = StoredSecrets();
        object salt = Scalar("SELECT KdfSalt FROM tblRoot");

        ConnectionTreeModel tree = LoadTree(null);
        ConnectionInfo changed = Connections(tree).Single(connection => connection.Name == "a");
        changed.Description = "changed";
        changed.Password = "another";
        Save(tree);

        Assert.That(StoredSecrets().Except(before).Count(), Is.EqualTo(1));
        Assert.That(Scalar("SELECT KdfSalt FROM tblRoot"), Is.EqualTo(salt));
        Assert.That(Load().Single(connection => connection.Name == "a").Password, Is.EqualTo("another"));
    }

    [Test]
    public void ANewMasterPasswordGetsANewSalt()
    {
        ConnectionInfo connection = Connection("a");
        Save(Tree(null, connection));
        object salt = Scalar("SELECT KdfSalt FROM tblRoot");
        ConnectionTreeModel tree = LoadTree(null);
        Root(tree).PasswordString = MasterPassword;

        Save(tree);

        Assert.That(Scalar("SELECT KdfSalt FROM tblRoot"), Is.Not.EqualTo(salt));
        AssertSameSecrets(connection, Connections(LoadTree(MasterPassword)).Single());
        Assert.Catch(() => LoadTree("wrong"));
    }

    // Without consent nothing changes, neither for this program nor for others.
    [TestCase(null)]
    [TestCase(MasterPassword)]
    public void AListWithTheEarlierEncryptionKeepsItWhenItIsSaved(string password)
    {
        ConnectionInfo connection = Connection("old");
        MakeEarlierList(password, connection);

        ConnectionTreeModel tree = LoadTree(password);
        Connections(tree).Single().Password = "changed";
        Save(tree);

        Assert.That(StoredSecrets(), Has.Count.EqualTo(4).And.None.StartsWith("v2:"));
        Assert.That(Scalar("SELECT COUNT(*) FROM tblRoot WHERE KdfAlgorithm IS NULL AND KdfSalt IS NULL"), Is.EqualTo(1));
        LegacyRijndaelCryptographyProvider earlier = new();
        Assert.That(earlier.Decrypt((string)Scalar("SELECT Password FROM tblCons"), Key(password)), Is.EqualTo("changed"));
        Assert.That(Connections(LoadTree(password)).Single().Password, Is.EqualTo("changed"));
    }

    /// <summary>The fourth number of the version must neither hinder the change nor get lost by it.</summary>
    [Test]
    public void AListWithLoginsOfEveryUserCanGetTheStrongerEncryption()
    {
        using PersonalLoginsSandbox user = new();
        MakeEarlierList(null, Connection("old"));
        using (IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings())
        {
            connector.Connect();
            SqlPersonalLogins.TurnOn(connector, false);
            Assert.That(SqlEncryptionUpgrade.IsPossible(connector), Is.True);
            Assert.That(SqlEncryptionUpgrade.Run(connector, Key(null)), Is.Not.Empty);
        }

        ConnectionTreeModel tree = LoadTree(null);
        Assert.That(Root(tree).PersonalLoginsDatabaseId, Is.Not.Null);
        List<string> secrets = StoredSecrets();
        Assert.That(secrets, Has.Count.EqualTo(4).And.All.StartsWith("v2:"));

        Connections(tree).Single().Description = "changed";
        Save(tree);

        Assert.That(StoredSecrets(), Is.EqualTo(secrets));
        Assert.That(Scalar("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.VersionFor(true).ToString()));
    }

    [Test]
    public void TablesOf331GetTheColumnsButKeepTheEncryption()
    {
        ConnectionInfo connection = Connection("old");
        MakeEarlierList(null, connection);
        foreach (string column in new[] { "KdfAlgorithm", "KdfIterations", "KdfSalt", "CipherMode" })
            Execute($"ALTER TABLE tblRoot DROP COLUMN {column}");
        Execute("UPDATE tblRoot SET ConfVersion = '3.3.1'");

        AssertSameSecrets(connection, Load().Single());

        Assert.That(Scalar("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
        Assert.That(StoredSecrets(), Has.None.StartsWith("v2:"));
        AssertUpgrade(null, connection);
    }

    // Version 3.3.2 without the row in tblRoot: an empty database that was prepared but never saved to
    [Test]
    public void TheUserFieldsAreKeptAfterTablesOf332([Values] bool hasRow)
    {
        ConnectionInfo first = Connection("first");
        if (hasRow)
            Save(Tree(null, first));
        else
            using (IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings())
                new SqlDatabaseMetaDataRetriever().GetDatabaseMetaData(connector);
        if (ServerType == "mssql")
            Execute("DECLARE @sql nvarchar(max) = (SELECT 'ALTER TABLE tblCons DROP CONSTRAINT ' + d.name FROM sys.default_constraints d JOIN sys.columns c "
                    + "ON c.default_object_id = d.object_id WHERE c.object_id = OBJECT_ID('tblCons') AND c.name = 'InheritUserFields'); EXEC(@sql)");
        Execute("ALTER TABLE tblCons DROP COLUMN UserFields");
        Execute("ALTER TABLE tblCons DROP COLUMN InheritUserFields");
        if (hasRow) Execute("UPDATE tblRoot SET ConfVersion = '3.3.2'");

        Assert.That(Load().Select(connection => connection.UserFields), Is.EqualTo(hasRow ? new[] { "" } : []));
        ConnectionInfo second = Connection("second");
        second.UserFields = "Site=Oslo\r\nMount=\"a;b\"";
        second.Inheritance.UserFields = true;
        Save(Tree(null, second));

        ConnectionInfo loaded = Load().Single();
        Assert.That((loaded.UserFields, loaded.Inheritance.UserFields), Is.EqualTo((second.UserFields, true)));
        Assert.That(Scalar("SELECT ConfVersion FROM tblRoot"), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion.ToString()));
    }

    [TestCase(null)]
    [TestCase(MasterPassword)]
    public void TheEncryptionIsChangedWithACopyOfTheTables(string password)
    {
        ConnectionInfo[] connections = [Connection("a"), Connection("b"), new() { Name = "without" }];
        MakeEarlierList(password, connections);
        ConnectionTreeModel loadedBefore = LoadTree(password);
        List<string> before = StoredSecrets();

        IReadOnlyList<string> copies = Upgrade(password);

        Assert.That(copies, Has.Count.EqualTo(2));
        Assert.That(StoredSecrets(), Has.Count.EqualTo(8).And.All.StartsWith("v2:"));
        Assert.That(StoredSecrets(copies[0]), Is.EquivalentTo(before));
        Assert.That(Scalar($"SELECT Protected FROM {copies[1]}"), Does.Not.StartWith("v2:"));
        AssertSameSecrets(connections[1], Connections(LoadTree(password)).Single(connection => connection.Name == "b"));
        Assert.That(Upgrade(password), Is.Empty, "a second time");

        // Another user still has the list open that was loaded before.
        Save(loadedBefore);
        Assert.That(StoredSecrets(), Has.Count.EqualTo(8).And.All.StartsWith("v2:"));
        Assert.That(Connections(LoadTree(password)), Has.Count.EqualTo(3));
    }

    // Earlier versions decrypt this value first. They get no key, ask for the password and load nothing. See also the version.
    [Test]
    public void AnEarlierProgramDoesNotOpenTheChangedList()
    {
        MakeEarlierList(null, Connection("a"));
        Upgrade(null);

        Assert.Throws<EncryptionException>(() => new LegacyRijndaelCryptographyProvider().Decrypt((string)Scalar("SELECT Protected FROM tblRoot"), Key(null)));
    }

    [Test]
    public void NothingChangesWithAWrongMasterPassword()
    {
        MakeEarlierList(MasterPassword, Connection("a"));

        AssertNothingChanges(() => Upgrade("wrong"), Throws.TypeOf<EncryptionException>());
    }

    [TestCase("backup")]
    [TestCase("connections")]
    [TestCase("root")]
    [TestCase("verified")]
    public void NothingChangesIfItIsInterrupted(string step)
    {
        ConnectionInfo connection = Connection("a");
        MakeEarlierList(null, connection, Connection("b"));
        SqlEncryptionUpgrade.StepDone = done =>
        {
            if (done == step) throw new InvalidOperationException("interrupted");
        };

        AssertNothingChanges(() => Upgrade(null), Throws.InvalidOperationException.With.Message.EqualTo("interrupted"));

        SqlEncryptionUpgrade.StepDone = _ => { };
        AssertUpgrade(null, connection);
    }

    [Test]
    public void ADamagedPasswordIsReportedAndNeverUsedOrLost([Values] bool earlierEncryption)
    {
        if (earlierEncryption) MakeEarlierList(null, Connection("good"), Connection("damaged"));
        else Save(Tree(null, Connection("good"), Connection("damaged")));
        // Not a multiple of the block size, or a value without its tag.
        string damaged = earlierEncryption ? "AAAAAAAAAAAAAAAAAAAAAAAAAAAA" : "v2:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        Execute($"UPDATE tblCons SET Password = '{damaged}' WHERE Name = 'damaged'");
        int messages = Runtime.MessageCollector.Messages.Count();

        ConnectionTreeModel tree = LoadTree(null);

        ConnectionInfo connection = Connections(tree).Single(c => c.Name == "damaged");
        Assert.That(connection.Password, Is.Empty);
        Assert.That(connection.RDGatewayPassword, Is.EqualTo("gateway damaged"));
        Assert.That(Runtime.MessageCollector.Messages.Skip(messages).Select(message => message.Text), Has.Some.Contains("damaged (Password)"));
        if (earlierEncryption) AssertNothingChanges(() => Upgrade(null), Throws.TypeOf<EncryptionException>().With.Message.Contains("damaged (Password)"));

        connection.Description = "changed";
        Save(tree);
        Assert.That(Scalar("SELECT Password FROM tblCons WHERE Name = 'damaged'"), Is.EqualTo(damaged));

        connection.Password = "entered again";
        Save(tree);
        Assert.That(Load().Single(c => c.Name == "damaged").Password, Is.EqualTo("entered again"));
        if (earlierEncryption) Assert.That(Upgrade(null), Has.Count.EqualTo(2));
    }

    [Test]
    public void APasswordOfAnotherConnectionOrColumnIsNotAccepted()
    {
        Save(Tree(null, Connection("a"), Connection("b")));
        string other = (string)Scalar("SELECT Password FROM tblCons WHERE Name = 'b'");
        Execute($"UPDATE tblCons SET Password = '{other}', VNCProxyPassword = Password WHERE Name = 'a'");
        // MySQL has already changed the column when it is read. Either way it is the value of another place.

        ConnectionInfo loaded = Load().Single(connection => connection.Name == "a");

        Assert.That((loaded.Password, loaded.VNCProxyPassword, loaded.RDGatewayPassword), Is.EqualTo(("", "", "gateway a")));
    }

    [TestCase("KdfIterations = 1")]
    [TestCase("KdfIterations = 2000000000")]
    [TestCase("KdfIterations = NULL")]
    [TestCase("KdfAlgorithm = 'Pbkdf2Sha1'")]
    [TestCase("KdfAlgorithm = NULL, KdfSalt = NULL")]
    [TestCase("KdfSalt = 'AAAA'")]
    [TestCase("CipherMode = 'CBC'")]
    public void DamagedEntriesInTheRootTableAreRefused(string change)
    {
        Save(Tree(null, Connection("a")));
        Execute($"UPDATE tblRoot SET {change}");
        List<string> before = StoredSecrets();

        Assert.Throws<EncryptionException>(() => LoadTree(null));
        Assert.Throws<EncryptionException>(() => Save(Tree(null, Connection("b"))));

        Assert.That(StoredSecrets(), Is.EqualTo(before));
    }

    [Test]
    public void TwoClientsAtTheSameTimeChangeItOnce()
    {
        ConnectionInfo connection = Connection("a");
        MakeEarlierList(null, connection);

        Task<IReadOnlyList<string>>[] clients = [Task.Run(() => Upgrade(null)), Task.Run(() => Upgrade(null))];
        Task.WaitAll(clients);

        Assert.That(clients.Select(client => client.Result.Count), Is.EquivalentTo(new[] { 0, 2 }));
        Assert.That(Copies(), Has.Count.EqualTo(2));
        AssertSameSecrets(connection, Load().Single());
    }

    [Test]
    public void ListsLoadedDuringTheChangeAreComplete()
    {
        ConnectionInfo[] connections = Enumerable.Range(0, 50).Select(i => Connection($"c{i}")).ToArray();
        MakeEarlierList(null, connections);

        Task<List<ConnectionInfo>>[] readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            List<ConnectionInfo> last = [];
            for (int i = 0; i < 5; i++)
            {
                last = Load();
                if (last.Any(connection => connection.Password != $"password {connection.Name}")) break;
            }
            return last;
        })).ToArray();
        Upgrade(null);
        Task.WaitAll(readers);

        foreach (Task<List<ConnectionInfo>> reader in readers)
            Assert.That(reader.Result.Select(connection => connection.Password), Is.EquivalentTo(connections.Select(connection => connection.Password)));
    }

    [Test]
    public void TheCopiesLeadBackToTheEarlierEncryption()
    {
        ConnectionInfo connection = Connection("a");
        MakeEarlierList(MasterPassword, connection);
        IReadOnlyList<string> copies = Upgrade(MasterPassword);

        Execute(Restore(copies[0], copies[1]));

        Assert.That(StoredSecrets(), Has.Count.EqualTo(4).And.None.StartsWith("v2:"));
        AssertSameSecrets(connection, Connections(LoadTree(MasterPassword)).Single());
    }

    [Test]
    public void OnlyTheCopiesAreDeleted()
    {
        MakeEarlierList(null, Connection("a"));
        Execute("CREATE TABLE tblCons_backup_mine (n int)");
        IReadOnlyList<string> copies = Upgrade(null);
        Assert.That(Copies(), Is.EquivalentTo(copies).IgnoreCase);

        using (IDatabaseConnector connector = Connect())
        {
            Assert.Throws<ArgumentException>(() => SqlEncryptionBackup.Delete(connector, ["tblCons"]));
            SqlEncryptionBackup.Delete(connector, SqlEncryptionBackup.Find(connector));
        }

        Assert.That(Copies(), Is.Empty);
        Assert.That(Scalar("SELECT COUNT(*) FROM tblCons_backup_mine"), Is.EqualTo(0));
        Assert.That(Load(), Has.Count.EqualTo(1));
    }

    [Test]
    public void ALongListIsChangedInReasonableTime()
    {
        ConnectionInfo[] connections = Enumerable.Range(0, 1500).Select(i => Connection($"c{i}")).ToArray();
        MakeEarlierList(null, connections);

        Stopwatch watch = Stopwatch.StartNew();
        Upgrade(null);

        TestContext.Out.WriteLine($"{ServerType}: 1500 connections in {watch.Elapsed.TotalSeconds:F1} s");
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(60)));
        Assert.That(Load().All(connection => connection.Password == $"password {connection.Name}"), Is.True);
    }

    [Test]
    public void APasswordThatDoesNotFitIsRefused()
    {
        ConnectionInfo connection = Connection("a");
        connection.Password = new string('x', 720);
        Save(Tree(null, connection));
        Assert.That(Load().Single().Password, Has.Length.EqualTo(720));

        connection.Password = new string('x', 1000);
        Assert.Throws<EncryptionException>(() => Save(Tree(null, connection)));

        Assert.That(Load().Single().Password, Has.Length.EqualTo(720));
    }

    [Test]
    public void AListWithoutAMasterPasswordGetsOneAndKeepsItsEncryption([Values] bool earlierEncryption)
    {
        ConnectionInfo connection = Connection("a");
        if (earlierEncryption) MakeEarlierList(null, connection);
        else Save(Tree(null, connection));

        string copy = SetMasterPassword(LoadTree(null), MasterPassword);

        try
        {
            AssertSameSecrets(connection, Connections(LoadTree(MasterPassword)).Single());
            Assert.That(StoredSecrets(), earlierEncryption ? Has.None.StartsWith("v2:") : Has.All.StartsWith("v2:"));
            ConnectionTreeModel copied = new XmlConnectionsDeserializer(() => Key(MasterPassword)).Deserialize(File.ReadAllText(copy), true);
            Assert.That(Root(copied).Password, Is.True);
            AssertSameSecrets(connection, Connections(copied).Single());
        }
        finally
        {
            File.Delete(copy);
        }
    }

    // The user was told that the damaged value stays until a new password is entered.
    [Test]
    public void AMasterPasswordDoesNotDeleteADamagedValue([Values] bool earlierEncryption)
    {
        if (earlierEncryption) MakeEarlierList(null, Connection("good"), Connection("damaged"));
        else Save(Tree(null, Connection("good"), Connection("damaged")));
        string damaged = earlierEncryption ? "AAAAAAAAAAAAAAAAAAAAAAAAAAAA" : "v2:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        Execute($"UPDATE tblCons SET Password = '{damaged}' WHERE Name = 'damaged'");

        File.Delete(SetMasterPassword(LoadTree(null), MasterPassword));

        Assert.That(Scalar("SELECT Password FROM tblCons WHERE Name = 'damaged'"), Is.EqualTo(damaged));
        List<ConnectionInfo> loaded = Connections(LoadTree(MasterPassword));
        Assert.That(loaded.Single(c => c.Name == "good").Password, Is.EqualTo("password good"));
        Assert.That(loaded.Single(c => c.Name == "damaged").RDGatewayPassword, Is.EqualTo("gateway damaged"));
    }

    // Both opened the list before one of them set the master password.
    [Test]
    public void TheMasterPasswordOfAnotherUserIsNotReplaced()
    {
        ConnectionInfo connection = Connection("a");
        Save(Tree(null, connection));
        ConnectionTreeModel later = LoadTree(null);
        File.Delete(SetMasterPassword(LoadTree(null), MasterPassword));

        Assert.Throws<MasterPasswordRequiredException>(() => SetMasterPassword(later, "another"));

        AssertSameSecrets(connection, Connections(LoadTree(MasterPassword)).Single());
    }

    private static string SetMasterPassword(ConnectionTreeModel tree, string password)
    {
        FakeMasterPasswordWindows windows = new();
        windows.Typed.Enqueue(password);
        HelloUnlock hello = new(new FakeWindowsHello { IsAvailable = false }, Path.Combine(Path.GetTempPath(), $"huherko-hello-{Guid.NewGuid():N}.json"));
        SqlConnectionsSaver saver = new(new SaveFilter(), new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")) { ExpectedKey = Key(null) };
        return new MasterPasswordGate(windows, hello, () => false).Protect(tree, ConnectionListIdentity.ForDatabase(), new DatabaseStorage(saver, Path.GetTempPath()));
    }

    // 0: keep, 1: change, -1: the window was closed
    [TestCase(0, false, 1)]
    [TestCase(1, true, 1)]
    [TestCase(-1, false, 2)]
    public void TheUserIsAskedOnceUnlessTheWindowIsOnlyClosed(int answer, bool isChanged, int questions)
    {
        MakeEarlierList(null, Connection("a"));
        ConnectionsService service = Runtime.ConnectionsService;
        PropertyInfo usingDatabase = typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.UsingDatabase))!;
        PropertyInfo treeModel = typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionTreeModel))!;
        (bool, ConnectionTreeModel) before = (service.UsingDatabase, service.ConnectionTreeModel);
        Func<TaskPrompt, IWin32Window, TaskAnswer> show = SqlEncryptionPrompt.Show;
        List<TaskPrompt> prompts = [];
        try
        {
            usingDatabase.SetValue(service, true);
            treeModel.SetValue(service, LoadTree(null));
            SqlEncryptionPrompt.Show = (prompt, _) =>
            {
                prompts.Add(prompt);
                return new TaskAnswer(DialogResult.OK, prompt.Commands.Count > 0 ? answer : -1, false);
            };

            SqlEncryptionPrompt.OfferAfterLoad();
            SqlEncryptionPrompt.OfferAfterLoad();
        }
        finally
        {
            SqlEncryptionPrompt.Show = show;
            usingDatabase.SetValue(service, before.Item1);
            treeModel.SetValue(service, before.Item2);
        }

        Assert.That(prompts.Count(prompt => prompt.Commands.Count > 0), Is.EqualTo(questions));
        Assert.That(StoredSecrets(), isChanged ? Has.All.StartsWith("v2:") : Has.None.StartsWith("v2:"));
        Assert.That(Load().Single().Password, Is.EqualTo("password a"));
    }

    private void AssertNothingChanges(Action action, NUnit.Framework.Constraints.IResolveConstraint expected)
    {
        string before = Contents();
        Assert.That(action, expected);
        Assert.That(Contents(), Is.EqualTo(before));
        Assert.That(Copies(), Is.Empty);

        string Contents() => string.Join(Environment.NewLine, new[] { "tblCons ORDER BY ConstantID", "tblRoot", "tblUpdate" }
            .SelectMany(table => Table($"SELECT * FROM {table}").Rows.Cast<DataRow>()).Select(row => string.Join("|", row.ItemArray)));
    }

    private void AssertUpgrade(string password, ConnectionInfo expected)
    {
        Assert.That(Upgrade(password), Has.Count.EqualTo(2));
        Assert.That(StoredSecrets(), Has.All.StartsWith("v2:"));
        AssertSameSecrets(expected, Connections(LoadTree(password)).Single(connection => connection.Name == expected.Name));
    }

    private static void AssertSameSecrets(ConnectionInfo expected, ConnectionInfo actual) =>
        Assert.That((actual.Password, actual.RDGatewayPassword, actual.VNCProxyPassword, actual.RDGatewayAccessToken),
            Is.EqualTo((expected.Password, expected.RDGatewayPassword, expected.VNCProxyPassword, expected.RDGatewayAccessToken)));

    /// <summary>As version 3.3.1 leaves it, apart from the empty columns.</summary>
    private void MakeEarlierList(string password, params ConnectionInfo[] connections)
    {
        LoadTree(null);
        string marker = new LegacyRijndaelCryptographyProvider().Encrypt(password == null ? "ThisIsNotProtected" : "ThisIsProtected", Key(password));
        Execute($"UPDATE tblRoot SET Protected = '{marker}', KdfAlgorithm = NULL, KdfIterations = NULL, KdfSalt = NULL, CipherMode = NULL");
        Save(Tree(password, connections));
        Assert.That(StoredSecrets(), Has.None.StartsWith("v2:"));
    }

    private static IReadOnlyList<string> Upgrade(string password)
    {
        using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        return SqlEncryptionUpgrade.Run(connector, Key(password));
    }

    private static SecureString Key(string password) => (password ?? "mR3m").ConvertToSecureString();

    private static ConnectionInfo Connection(string name)
    {
        ConnectionInfo connection = new()
        {
            Name = name, Hostname = "host.example", Password = $"password {name}", RDGatewayPassword = $"gateway {name}", VNCProxyPassword = "ąę €", RDGatewayAccessToken = new string('t', 5000)
        };
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }

    private static ConnectionTreeModel Tree(string password, params ConnectionInfo[] connections)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        if (password != null) root.PasswordString = password;
        foreach (ConnectionInfo connection in connections) root.AddChild(connection);
        ConnectionTreeModel tree = new();
        tree.AddRootNode(root);
        return tree;
    }

    private static RootNodeInfo Root(ConnectionTreeModel tree) => tree.RootNodes.OfType<RootNodeInfo>().First();

    private static List<ConnectionInfo> Connections(ConnectionTreeModel tree) => Root(tree).GetRecursiveChildList().ToList();

    private static void Save(ConnectionTreeModel tree) =>
        new SqlConnectionsSaver(new SaveFilter(), new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")).Save(tree);

    private static List<ConnectionInfo> Load() => Connections(LoadTree(null));

    private static ConnectionTreeModel LoadTree(string password) =>
        new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider(""))
        {
            AuthenticationRequestor = () => password == null ? throw new InvalidOperationException("Nobody should be asked.") : Key(password)
        }.Load();

    private static IReadOnlyList<string> Copies()
    {
        using IDatabaseConnector connector = Connect();
        return SqlEncryptionBackup.Find(connector);
    }

    private static List<string> StoredSecrets(string table = "tblCons") =>
        Table($"SELECT Password, RDGatewayPassword, VNCProxyPassword, RDGatewayAccessToken FROM {table} ORDER BY Name").Rows.Cast<DataRow>()
            .SelectMany(row => row.ItemArray).OfType<string>().Where(value => value.Length > 0).ToList();

    private static object Scalar(string sql) => Table(sql).Rows[0][0];

    private static DataTable Table(string sql)
    {
        using IDatabaseConnector connector = Connect();
        using DbCommand command = connector.DbCommand(sql);
        using DbDataReader reader = command.ExecuteReader();
        DataTable table = new();
        for (int i = 0; i < reader.FieldCount; i++) table.Columns.Add(reader.GetName(i), typeof(object));
        while (reader.Read())
        {
            object[] values = new object[reader.FieldCount];
            reader.GetValues(values);
            table.Rows.Add(values);
        }
        return table;
    }

    private static void Execute(string sql)
    {
        using IDatabaseConnector connector = Connect();
        using DbCommand command = connector.DbCommand(sql);
        command.ExecuteNonQuery();
    }

    private static IDatabaseConnector Connect()
    {
        IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        connector.Connect();
        return connector;
    }
}
