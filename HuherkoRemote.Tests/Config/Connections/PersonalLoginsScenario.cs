using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>Logins of every user in a shared database, the same for SQL Server and MySQL. The settings name the database.</summary>
internal static class PersonalLoginsScenario
{
    private const string Secrets = "SELECT Password, RDGatewayPassword, RDGatewayAccessToken, VNCProxyPassword FROM {0} ORDER BY Name";
    private const string UserNames = "SELECT Username, Domain, RDGatewayUsername, RDGatewayDomain, VNCProxyUsername FROM {0} ORDER BY Name";

    /// <summary>On without deleting anything, a save, and off again.</summary>
    public static void TheLoginOfAUserNeverGetsIntoTheDatabase()
    {
        using PersonalLoginsSandbox user = new();
        Save(Tree(Shared("a"), Shared("b")));
        Assert.That(LoadRoot().PersonalLoginsDatabaseId, Is.Null, "Off by default");
        string names = Text(UserNames);

        Assert.That(TurnOn(false), Is.Null);

        ConnectionTreeModel tree = Load();
        RootNodeInfo root = Root(tree);
        Assert.That(root.PersonalLoginsDatabaseId, Is.Not.Null.And.Not.Empty);
        Assert.That(Version(), Is.EqualTo(SqlDatabaseVersionVerifier.VersionFor(true)));
        Assert.That(root.Children.Select(connection => connection.Password), Is.All.EqualTo(""));

        ConnectionInfo a = root.Children.Single(connection => connection.Name == "a");
        user.Typed = new LoginAnswer(new PersonalLogin("my-name", "MY", "my-password"), true);
        Assert.That(PersonalLogins.Resolve(a, null, ConnectionInfo.Force.None, null, out SessionLogins logins), Is.True);
        Assert.That(PersonalLogins.Apply(a, logins).Password, Is.EqualTo("my-password"));

        // As the program does it, with values that get into the list by other ways.
        a.Description = "changed";
        a.Username = "my-name";
        a.Password = a.RDGatewayPassword = a.VNCProxyPassword = "my-password";
        ConnectionInfo imported = Shared("imported");
        root.AddChild(imported);
        Save(tree);

        Assert.That(Scalar("SELECT Description FROM tblCons WHERE Name = 'a'"), Is.EqualTo("changed"));
        Assert.That(Text("SELECT * FROM {0}"), Does.Not.Contain("my-name"));
        Assert.That(Text("SELECT * FROM {0} WHERE Name = 'imported'"), Does.Not.Contain("shared-"));
        Assert.That(Text("SELECT Password, RDGatewayPassword, VNCProxyPassword, Username FROM {0} WHERE Name = 'imported'"), Is.EqualTo("|||"));
        Execute("DELETE FROM tblCons WHERE Name = 'imported'");
        Assert.That(Text(UserNames), Is.EqualTo(names));

        // The next start finds the login on this computer, for the same database and connection.
        RootNodeInfo again = LoadRoot();
        Assert.That(again.PersonalLoginsDatabaseId, Is.EqualTo(root.PersonalLoginsDatabaseId));
        Assert.That(PersonalLogins.WithRememberedLogin(again.Children.Single(connection => connection.Name == "a")).Password, Is.EqualTo("my-password"));

        using (IDatabaseConnector connector = Connect())
            SqlPersonalLogins.TurnOff(connector);

        root = LoadRoot();
        Assert.That(root.PersonalLoginsDatabaseId, Is.Null);
        Assert.That(Version(), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion));
        Assert.That(root.Children.Select(connection => connection.Password), Is.All.EqualTo("shared-password"));
        Assert.That(root.Children.Select(connection => connection.RDGatewayAccessToken), Is.All.EqualTo("shared-token"));

        // Turning it on again does not lose the logins of the users.
        TurnOn(false);
        Assert.That(LoadRoot().PersonalLoginsDatabaseId, Is.EqualTo(again.PersonalLoginsDatabaseId));
    }

    public static void SharedPasswordsAreCopiedBeforeTheyAreDeleted()
    {
        using PersonalLoginsSandbox user = new();
        Save(Tree(Shared("a"), Shared("b")));
        string secrets = Text(Secrets);
        string names = Text(UserNames);

        string backup = TurnOn(true);

        Assert.That(Text(Secrets), Is.EqualTo("|||\n|||"));
        Assert.That(Text(UserNames), Is.EqualTo(names));
        Assert.That(Text(string.Format(Secrets, backup)), Is.EqualTo(secrets));
        Assert.That(LoadRoot().Children.Select(connection => connection.Username), Is.All.EqualTo("shared-name"));

        ConnectionTreeModel tree = Load();
        Root(tree).Children[0].Description = "changed";
        Save(tree);
        Assert.That(Text(Secrets), Is.EqualTo("|||\n|||"));
    }

    /// <summary>A client whose list is older than the change of the setting, in both directions.</summary>
    public static void AListFromBeforeTheChangeIsNotSaved()
    {
        using PersonalLoginsSandbox user = new();
        Save(Tree(Shared("a")));
        ConnectionTreeModel shared = Load();
        TurnOn(true);
        Root(shared).Children[0].Password = "typed for everyone";

        Assert.Throws<InvalidOperationException>(() => Save(shared));
        Assert.That(Text(Secrets), Is.EqualTo("|||"));

        ConnectionTreeModel personal = Load();
        using (IDatabaseConnector connector = Connect())
            SqlPersonalLogins.TurnOff(connector);
        Assert.Throws<InvalidOperationException>(() => Save(personal));
        Assert.That(Version(), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion));
    }

    /// <summary>Without the table with the ID, the logins must not be taken for shared ones.</summary>
    public static void TheSettingIsNotGuessedIfItCannotBeRead()
    {
        using PersonalLoginsSandbox user = new();
        Save(Tree(Shared("a")));
        ConnectionTreeModel shared = Load();
        TurnOn(false);
        Execute($"DROP TABLE {SqlPersonalLogins.TableName}");

        Assert.Throws<InvalidOperationException>(() => Load());
        Assert.Throws<InvalidOperationException>(() => Save(shared));
        Assert.That(Version(), Is.EqualTo(SqlDatabaseVersionVerifier.VersionFor(true)));
    }

    /// <summary>The upgrades of the tables write a version without the setting.</summary>
    public static void AnUpgradeKeepsTheSetting()
    {
        using PersonalLoginsSandbox user = new();
        Save(Tree(Shared("a")));
        TurnOn(false);
        Execute("UPDATE tblRoot SET ConfVersion = '3.3.0.1'");

        Assert.That(LoadRoot().PersonalLoginsDatabaseId, Is.Not.Null);
        Assert.That(Version(), Is.EqualTo(SqlDatabaseVersionVerifier.VersionFor(true)));

        // An upgrade that was interrupted before that
        Execute($"UPDATE tblRoot SET ConfVersion = '{SqlDatabaseVersionVerifier.CurrentVersion}'");
        ConnectionTreeModel tree = Load();
        Assert.That(Root(tree).PersonalLoginsDatabaseId, Is.Not.Null);
        Save(tree);
        Assert.That(Version(), Is.EqualTo(SqlDatabaseVersionVerifier.VersionFor(true)));
    }

    /// <summary>What the earlier versions of the program do: only the version that they know is saved to.</summary>
    public static void ADatabaseOfALaterVersionIsNotChanged()
    {
        Save(Tree(Shared("a")));
        Execute("UPDATE tblRoot SET ConfVersion = '99.0'");
        string secrets = Text(Secrets);

        Assert.Throws<InvalidOperationException>(() => TurnOn(true));

        Assert.That(Text(Secrets), Is.EqualTo(secrets));
        Assert.That(Version(), Is.EqualTo(new Version(99, 0)));
    }

    private static string TurnOn(bool deletePasswords)
    {
        using IDatabaseConnector connector = Connect();
        return SqlPersonalLogins.TurnOn(connector, deletePasswords);
    }

    private static ConnectionInfo Shared(string name)
    {
        ConnectionInfo connection = PersonalLoginsSandbox.Connection(name);
        connection.Username = connection.RDGatewayUsername = connection.VNCProxyUsername = "shared-name";
        connection.Domain = connection.RDGatewayDomain = "shared-domain";
        connection.Password = connection.RDGatewayPassword = connection.VNCProxyPassword = "shared-password";
        connection.RDGatewayAccessToken = "shared-token";
        return connection;
    }

    private static ConnectionTreeModel Tree(params ConnectionInfo[] connections)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        foreach (ConnectionInfo connection in connections) root.AddChild(connection);
        ConnectionTreeModel tree = new();
        tree.AddRootNode(root);
        return tree;
    }

    private static RootNodeInfo Root(ConnectionTreeModel tree) => tree.RootNodes.OfType<RootNodeInfo>().First();

    private static RootNodeInfo LoadRoot() => Root(Load());

    private static ConnectionTreeModel Load() =>
        new SqlConnectionsLoader(new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")).Load();

    private static void Save(ConnectionTreeModel tree) =>
        new SqlConnectionsSaver(new SaveFilter(), new LocalConnectionPropertiesXmlSerializer(), new InMemoryStringDataProvider("")).Save(tree);

    private static IDatabaseConnector Connect()
    {
        IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
        connector.Connect();
        return connector;
    }

    private static Version Version() => new((string)Scalar("SELECT ConfVersion FROM tblRoot"));

    private static object Scalar(string sql)
    {
        using IDatabaseConnector connector = Connect();
        using DbCommand command = connector.DbCommand(sql);
        return command.ExecuteScalar();
    }

    private static void Execute(string sql)
    {
        using IDatabaseConnector connector = Connect();
        using DbCommand command = connector.DbCommand(sql);
        command.ExecuteNonQuery();
    }

    /// <summary>The rows of a query, one per line. {0} stands for the table with the connections.</summary>
    private static string Text(string sql)
    {
        using IDatabaseConnector connector = Connect();
        using DbCommand command = connector.DbCommand(string.Format(sql, "tblCons"));
        using DbDataReader reader = command.ExecuteReader();
        List<string> rows = [];
        while (reader.Read())
        {
            object[] values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add(string.Join("|", values));
        }

        return string.Join("\n", rows);
    }
}
