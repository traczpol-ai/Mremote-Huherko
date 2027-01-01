using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>A list in a database that somebody changed without its master password, the same for SQL Server and MySQL. The settings name the database.</summary>
internal static class DatabaseMarkScenario
{
    private const string Password = "Główne hasło";

    /// <summary>What can be changed in the tables, and decides where a login goes or what is started.</summary>
    public static readonly string[] Changes =
    [
        "UPDATE tblCons SET Hostname = 'other.example' WHERE Name = 'srv'",
        "UPDATE tblCons SET Port = 2222 WHERE Name = 'srv'",
        "UPDATE tblCons SET Hostname = 'other.example' WHERE Name = 'folder'",
        "UPDATE tblCons SET InheritHostname = 1 WHERE Name = 'srv'",
        "UPDATE tblCons SET InheritPassword = 0 WHERE Name = 'inheriting'",
        "UPDATE tblCons SET ParentID = 'b0000000-0000-4000-8000-000000000000' WHERE Name = 'srv'",
        "UPDATE tblCons SET PositionID = 99 WHERE Name = 'srv'",
        "UPDATE tblCons SET SSHOptions = '-v' WHERE Name = 'srv'",
        "UPDATE tblCons SET SSHTunnelConnectionName = 'other' WHERE Name = 'srv'",
        "UPDATE tblCons SET PreExtApp = 'tool' WHERE Name = 'srv'",
        "UPDATE tblCons SET ExternalCredentialProvider = 'DelineaSecretServer' WHERE Name = 'srv'",
        "UPDATE tblCons SET PluginData = '{}' WHERE Name = 'srv'",
        "UPDATE tblCons SET UserFields = 'x=y' WHERE Name = 'srv'",
        "UPDATE tblCons SET UseEntraSso = 1 WHERE Name = 'srv'",
        "UPDATE tblCons SET VNCRedirectClipboard = NULL WHERE Name = 'srv'",
        "UPDATE tblCons SET Password = '' WHERE Name = 'srv'",
        "DELETE FROM tblCons WHERE Name = 'srv'"
    ];

    public static void AChangeIsRecognized(string change)
    {
        using Computer computer = new();
        Save(Sample());
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Execute(change);

        computer.Start();
        RootNodeInfo root = Load();

        Assert.That(root.Content, Is.EqualTo(ConnectionListContent.Changed));
        Assert.That(computer.Questions, Is.EqualTo(new[] { "changed" }));
        Assert.That(root.GetRecursiveChildList(), Is.Not.Empty, "the list can still be opened");

        // and by somebody who has never seen the list
        using Computer another = new();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
    }

    public static void EveryValueIsTheSameWhenItIsReadAgain()
    {
        using Computer computer = new();
        ConnectionInfo long1 = ConnectionInfoSamples.WithEveryProperty(OptionsDBsPage.Default.SQLServerType == "mysql" ? "Éàü" : "Zażół");
        long1.ReplacePluginProperties([new("key", new string('ó', 9000) + "\r\n  ")]);
        long1.Description = " spaces  ";
        Save(Root(long1, ConnectionInfoSamples.WithEveryInheritance(), Connection("plain", "")));

        RootNodeInfo root = Load();
        Assert.That(root.Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Save(root);
        Save(Load());

        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Assert.That(computer.Questions, Is.Empty);
    }

    /// <summary>A save must not make the changed list look like an unchanged one.</summary>
    public static void AChangedListStaysOneUntilSomebodyTrustsIt()
    {
        using Computer computer = new();
        Save(Sample());
        Execute(Changes[0]);
        RootNodeInfo root = Load();
        root.GetRecursiveChildList().First().Description = "changed by the user";
        Save(root);
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));

        computer.Start();
        computer.Trusts = true;
        Assert.That(Load().Content, Is.Not.EqualTo(ConnectionListContent.Changed));
        Assert.That(computer.Questions, Is.EqualTo(new[] { "changed" }));

        computer.Start();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        using Computer another = new();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged), "for the other users too");
        Assert.That(another.Questions.Concat(computer.Questions), Is.Empty);
    }

    /// <summary>The list is loaded again after every change of another user, in the background.</summary>
    public static void ARefreshOpensNoWindowButTheConnectionsAsk()
    {
        using Computer computer = new();
        Save(Sample());
        Load();
        Execute(Changes[0]);

        RootNodeInfo root = Load();

        Assert.That(computer.Questions, Is.Empty);
        ConnectionInfo server = root.GetRecursiveChildList().Single(connection => connection.Name == "srv");
        Assert.That(ConnectionListTrust.Allow(server), Is.False);
        Assert.That(computer.Questions.Single(), Does.Contain("other.example").And.Not.Contain("secret"));

        computer.Trusts = true;
        Assert.That(ConnectionListTrust.Allow(server), Is.True);
        computer.Start();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Assert.That(computer.Questions, Is.Empty);
    }

    /// <summary>As when an administrator restores a backup: one question, and then everything goes on.</summary>
    public static void AnOlderCopyIsAskedAboutOnce()
    {
        using Computer computer = new();
        RootNodeInfo list = Sample();
        Save(list);
        CopyTables();
        list.GetRecursiveChildList().Single(connection => connection.Name == "srv").Hostname = "new.example";
        Save(list);
        Save(list);
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        RestoreTables();

        computer.Start();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
        computer.Start();
        computer.Trusts = true;
        RootNodeInfo root = Load();
        Assert.That(computer.Questions, Is.EqualTo(new[] { "older" }));
        Save(root);

        computer.Start();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Assert.That(computer.Questions, Is.Empty);

        // The mark of another list: the number does not matter then.
        SqlListMemory.Remember(ConnectionListIdentity.ForDatabase(), "another list", 1);
        computer.Trusts = false;
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
    }

    /// <summary>Saved by a version without the mark. Once this computer has seen one, it does not go back.</summary>
    public static void AListWithoutAMarkGetsOneAndMustNotLoseIt()
    {
        using Computer computer = new();
        Save(Sample());
        RemoveMark();
        using (Computer first = new())
        {
            RootNodeInfo root = Load();
            Assert.That(root.Content, Is.EqualTo(ConnectionListContent.NotMarked));
            Save(root);
            Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
            RemoveMark();
            first.Start();
            Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
            Assert.That(first.Questions, Is.EqualTo(new[] { "changed" }));
        }
    }

    public static void AnotherMasterPasswordKeepsTheMark()
    {
        using Computer computer = new();
        Save(Sample());
        RootNodeInfo root = Load();
        long before = root.DatabaseMark.Save;
        root.PasswordString = "Inne hasło";
        Save(root);

        root = Load("Inne hasło");
        Assert.That(root.Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Assert.That(root.DatabaseMark.Save, Is.GreaterThan(before));
        Execute(Changes[0]);
        Assert.That(Load("Inne hasło").Content, Is.EqualTo(ConnectionListContent.Changed));
    }

    public static void LoginsOfEveryUserKeepTheMark()
    {
        using Computer computer = new();
        using PersonalLoginsSandbox sandbox = new();
        Save(Sample());

        foreach (bool deletePasswords in new[] { false, true })
        {
            Switch(key => SqlPersonalLogins.TurnOn(key.Connector, deletePasswords, key.Key));
            RootNodeInfo root = Load();
            Assert.That(root.PersonalLoginsDatabaseId, Is.Not.Null);
            Assert.That(root.Content, Is.EqualTo(ConnectionListContent.Unchanged));
            Save(root);
            Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
            Switch(key => SqlPersonalLogins.TurnOff(key.Connector, key.Key));
            Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
        }

        // Only the setting is changed, so that logins would be used and stored in another way.
        Execute($"UPDATE tblRoot SET ConfVersion = '{SqlDatabaseVersionVerifier.VersionFor(true)}'");
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
        Execute($"UPDATE tblRoot SET ConfVersion = '{SqlDatabaseVersionVerifier.VersionFor(false)}'");

        // A changed list does not become a good one by that.
        Execute(Changes[0]);
        Switch(key => SqlPersonalLogins.TurnOn(key.Connector, false, key.Key));
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
        Assert.Throws<MasterPasswordRequiredException>(() => Switch(key => SqlPersonalLogins.TurnOff(key.Connector)));
    }

    public static void AReadOnlyUserIsNotAskedAgainAboutTheSameList()
    {
        using Computer computer = new();
        Save(Sample());
        Execute(Changes[0]);
        string stored = Protected();
        OptionsDBsPage.Default.SQLReadOnly = true;
        computer.Trusts = true;
        Load();

        computer.Start();
        Assert.That(Load().Content, Is.Not.EqualTo(ConnectionListContent.Changed));
        Assert.That(computer.Questions, Is.Empty);
        Assert.That(Protected(), Is.EqualTo(stored), "nothing was written");

        Execute(Changes[1]);
        computer.Trusts = false;
        computer.Start();
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Changed));
    }

    /// <summary>The key is public there, so a mark would only pretend to protect.</summary>
    public static void WithoutAMasterPasswordThereIsNoMark()
    {
        using Computer computer = new();
        RootNodeInfo list = Sample();
        list.PasswordString = "";
        Save(list);
        Execute(Changes[0]);

        RootNodeInfo root = Load();

        Assert.That(root.Content, Is.EqualTo(ConnectionListContent.NotMarked));
        Assert.That(root.DatabaseMark, Is.Null);
    }

    public static void TheEarlierEncryptionHasNoMarkUntilItIsChanged()
    {
        using Computer computer = new();
        Save(Sample());
        SqlListMemory.Forget(ConnectionListIdentity.ForDatabase());
        string marker = new LegacyRijndaelCryptographyProvider().Encrypt("ThisIsProtected", Key(Password));
        Execute("DELETE FROM tblCons");
        Execute($"UPDATE tblRoot SET Protected = '{marker}', KdfAlgorithm = NULL, KdfIterations = NULL, KdfSalt = NULL, CipherMode = NULL");
        Save(Sample());
        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.NotMarked));

        using (IDatabaseConnector connector = Connect())
            Assert.That(SqlEncryptionUpgrade.Run(connector, Key(Password)), Is.Not.Empty);
        RootNodeInfo root = Load();
        Assert.That(root.Content, Is.EqualTo(ConnectionListContent.NotMarked));
        Save(root);

        Assert.That(Load().Content, Is.EqualTo(ConnectionListContent.Unchanged));
    }

    /// <summary>Two clients save and two others load all the time. Nobody may be warned.</summary>
    public static void ClientsAtTheSameTimeCauseNoFalseAlarm()
    {
        using Computer computer = new();
        Save(Many("start"));
        using CancellationTokenSource done = new();
        ConcurrentBag<ConnectionListContent> seen = [];
        Task[] readers = Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
        {
            do seen.Add(Load().Content);
            while (!done.IsCancellationRequested);
        })).ToArray();
        try
        {
            Task.WaitAll(Enumerable.Range(0, 2).Select(user => Task.Run(() =>
            {
                for (int i = 0; i < 12; i++) Save(Many($"user{user}"));
            })).ToArray());
        }
        finally
        {
            done.Cancel();
            Task.WaitAll(readers);
        }

        TestContext.Out.WriteLine($"{seen.Count} loads during 24 saves");
        Assert.That(seen, Is.All.EqualTo(ConnectionListContent.Unchanged));
        RootNodeInfo root = Load();
        Assert.That(root.Content, Is.EqualTo(ConnectionListContent.Unchanged));
        Assert.That(root.DatabaseMark.Save, Is.EqualTo(25));
        Assert.That(computer.Questions, Is.Empty);
    }

    private static RootNodeInfo Many(string owner) =>
        Root(Enumerable.Range(0, 200).Select(i => Connection($"{owner} {i}", "secret")).ToArray());

    private static RootNodeInfo Sample()
    {
        ContainerInfo folder = new("a0000000-0000-4000-8000-000000000001") { Name = "folder", Password = "of the folder", Hostname = "folder.example" };
        folder.Inheritance.TurnOffInheritanceCompletely();
        ConnectionInfo server = Connection("srv", "secret");
        ConnectionInfo inheriting = Connection("inheriting", "");
        inheriting.Inheritance.Password = true;
        folder.AddChild(server);
        folder.AddChild(inheriting);
        return Root(folder, Connection("other", "another secret"));
    }

    private static ConnectionInfo Connection(string name, string password)
    {
        ConnectionInfo connection = new() { Name = name, Hostname = $"{name}.example", Password = password };
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }

    private static RootNodeInfo Root(params ConnectionInfo[] children)
    {
        RootNodeInfo root = new(RootNodeType.Connection) { PasswordString = Password };
        foreach (ConnectionInfo child in children) root.AddChild(child);
        return root;
    }

    private static void Save(RootNodeInfo root)
    {
        ConnectionTreeModel tree = new();
        tree.AddRootNode(root);
        new SqlConnectionsSaver(new SaveFilter(), new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")).Save(tree);
    }

    private static RootNodeInfo Load(string password = Password) =>
        new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")) { AuthenticationRequestor = () => Key(password) }
            .Load().RootNodes.OfType<RootNodeInfo>().First();

    private static SecureString Key(string password) => password.ConvertToSecureString();

    private static void Switch(Action<(IDatabaseConnector Connector, SecureString Key)> change)
    {
        using IDatabaseConnector connector = Connect();
        change((connector, Key(Password)));
    }

    /// <summary>As the version before the mark wrote the row.</summary>
    private static void RemoveMark()
    {
        using IDatabaseConnector connector = Connect();
        ICryptographyProvider provider = SqlCryptographyProvider.For(SqlDatabaseMetaDataRetriever.ReadMetaData(connector));
        Execute($"UPDATE tblRoot SET Protected = '{provider.Encrypt("ThisIsProtected", Key(Password))}'");
    }

    private static void CopyTables()
    {
        foreach (string table in new[] { "Cons", "Root" })
            Execute(OptionsDBsPage.Default.SQLServerType == "mysql" ? $"CREATE TABLE copy{table} AS SELECT * FROM tbl{table}" : $"SELECT * INTO copy{table} FROM tbl{table}");
    }

    private static void RestoreTables()
    {
        Execute("UPDATE tblCons SET Hostname = (SELECT c.Hostname FROM copyCons c WHERE c.ConstantID = tblCons.ConstantID)");
        Execute("DELETE FROM tblRoot");
        Execute("INSERT INTO tblRoot SELECT * FROM copyRoot");
    }

    private static string Protected()
    {
        using IDatabaseConnector connector = Connect();
        return SqlDatabaseMetaDataRetriever.ReadMetaData(connector).Protected;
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

    /// <summary>A computer that has never seen the list, with a user who does not trust a changed one.</summary>
    private sealed class Computer : IDisposable
    {
        private readonly Func<string, bool, bool> _askForDatabase = ConnectionListTrust.AskForDatabase;
        private readonly Func<string, ConnectionListTrust.Answer> _askForConnection = ConnectionListTrust.AskForConnection;
        private readonly string _memory = OptionsSecurityPage.Default.MarkedDatabases;

        public Computer()
        {
            OptionsSecurityPage.Default.MarkedDatabases = "";
            ConnectionListTrust.AskForDatabase = (_, isOlder) =>
            {
                Questions.Add(isOlder ? "older" : "changed");
                return Trusts;
            };
            ConnectionListTrust.AskForConnection = text =>
            {
                Questions.Add(text);
                return Trusts ? ConnectionListTrust.Answer.TrustList : ConnectionListTrust.Answer.Refuse;
            };
            Start();
        }

        public bool Trusts { get; set; }

        public List<string> Questions { get; } = [];

        /// <summary>The program starts anew.</summary>
        public void Start()
        {
            ConnectionListTrust.ForgetAnswers();
            Questions.Clear();
        }

        public void Dispose()
        {
            ConnectionListTrust.AskForDatabase = _askForDatabase;
            ConnectionListTrust.AskForConnection = _askForConnection;
            OptionsSecurityPage.Default.MarkedDatabases = _memory;
            ConnectionListTrust.ForgetAnswers();
        }
    }
}
