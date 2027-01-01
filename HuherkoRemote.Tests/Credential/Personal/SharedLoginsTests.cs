using System.Data;
using System.Linq;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Credential.Personal;

/// <summary>While every user has their own logins, a save never changes the ones in the database.</summary>
[NonParallelizable]
public class SharedLoginsTests
{
    private static readonly string[] Columns =
        ["Username", "Domain", "Password", "RDGatewayUsername", "RDGatewayDomain", "RDGatewayPassword", "RDGatewayAccessToken", "VNCProxyUsername", "VNCProxyPassword"];

    private readonly SecureString _key = "synthetic key".ConvertToSecureString();

    [TearDown]
    public void TearDown() => Runtime.MessageCollector.ClearMessages();

    [Test]
    public void ALoadedListHasNoPasswordsAndASaveKeepsThoseInTheDatabase()
    {
        DataTable table = Serialize(Root(null, Filled("shared")), false);
        object[] before = Row(table, 0);

        RootNodeInfo root = Load(table);
        ConnectionInfo loaded = root.GetRecursiveChildList().Single();

        Assert.That((loaded.Password, loaded.RDGatewayPassword, loaded.RDGatewayAccessToken, loaded.VNCProxyPassword), Is.EqualTo(("", "", "", "")));
        Assert.That(loaded.Username, Is.EqualTo("shared Username"));

        // Whatever gets into the connection, for example from a plugin.
        Fill(loaded, "typed");
        loaded.Description = "changed";
        DataTable saved = Serialize(root, true);

        Assert.That(Row(saved, 0), Is.EqualTo(before));
        Assert.That(saved.Rows[0]["Description"], Is.EqualTo("changed"));
    }

    [Test]
    public void ANewOrCopiedConnectionIsSavedWithoutLogins()
    {
        RootNodeInfo root = Load(Serialize(Root(null, Filled("shared")), false));
        ConnectionInfo copy = root.GetRecursiveChildList().Single().Clone();
        root.AddChild(copy);
        root.AddChild(Filled("imported"));

        DataTable saved = Serialize(root, true);

        Assert.That(saved.Rows.Count, Is.EqualTo(3));
        foreach (int row in new[] { 1, 2 })
            Assert.That(Row(saved, row), Is.All.EqualTo(""));
    }

    [Test]
    public void TheUserNameForAPasswordVaultIsSharedAsBefore()
    {
        ConnectionInfo connection = Filled("shared");
        connection.ExternalCredentialProvider = ExternalCredentialProvider.VaultOpenbao;
        RootNodeInfo root = Load(Serialize(Root(null, connection), false));
        ConnectionInfo loaded = root.GetRecursiveChildList().Single();
        loaded.Username = "other name in the vault";
        loaded.Password = "typed";

        DataTable saved = Serialize(root, true);

        Assert.That(saved.Rows[0]["Username"], Is.EqualTo("other name in the vault"));
        Assert.That(Decrypt(saved.Rows[0]["Password"]), Is.EqualTo("shared Password"));
    }

    // The value of the connection itself, not the one of the folder.
    [Test]
    public void AnInheritedLoginIsNotMixedUp()
    {
        ContainerInfo folder = new() { Name = "folder" };
        Fill(folder, "folder");
        ConnectionInfo connection = Filled("own");
        folder.AddChild(connection);
        DataTable table = Serialize(Root(null, folder), false);
        DataRow row = table.Rows.Cast<DataRow>().Single(r => (string)r["ConstantID"] == connection.ConstantID);
        row["InheritUsername"] = row["InheritPassword"] = true;

        DataTable saved = Serialize(Load(table), true);

        DataRow savedRow = saved.Rows.Cast<DataRow>().Single(r => (string)r["ConstantID"] == connection.ConstantID);
        Assert.That(savedRow["Username"], Is.EqualTo("own Username"));
        Assert.That(Decrypt(savedRow["Password"]), Is.EqualTo("own Password"));
    }

    [Test]
    public void TheVersionTellsOtherProgramsNotToSave()
    {
        Assert.That(SqlDatabaseVersionVerifier.VersionFor(false), Is.EqualTo(SqlDatabaseVersionVerifier.CurrentVersion));
        Assert.That(SqlDatabaseVersionVerifier.HasPersonalLogins(SqlDatabaseVersionVerifier.CurrentVersion), Is.False);

        System.Version personal = SqlDatabaseVersionVerifier.VersionFor(true);
        Assert.That(SqlDatabaseVersionVerifier.HasPersonalLogins(personal), Is.True);
        Assert.That(personal, Is.GreaterThan(SqlDatabaseVersionVerifier.CurrentVersion));
        // The width of the column
        Assert.That(personal.ToString(), Has.Length.LessThanOrEqualTo(15));
    }

    private DataTable Serialize(RootNodeInfo root, bool hasPersonalLogins) =>
        new DataTableSerializer(new SaveFilter(), new LegacyRijndaelCryptographyProvider(), _key, hasPersonalLogins).Serialize(root);

    private RootNodeInfo Load(DataTable table) =>
        new DataTableDeserializer(new LegacyRijndaelCryptographyProvider(), _key, "database").Deserialize(table).RootNodes.OfType<RootNodeInfo>().Single();

    private object[] Row(DataTable table, int index) => Columns.Select(column =>
        column is "Password" or "RDGatewayPassword" or "RDGatewayAccessToken" or "VNCProxyPassword" ? Decrypt(table.Rows[index][column]) : table.Rows[index][column]).ToArray();

    private string Decrypt(object stored) => (string)stored == "" ? "" : new LegacyRijndaelCryptographyProvider().Decrypt((string)stored, _key);

    private static RootNodeInfo Root(string databaseId, ConnectionInfo child)
    {
        RootNodeInfo root = PersonalLoginsSandbox.Root(databaseId);
        root.AddChild(child);
        return root;
    }

    private static ConnectionInfo Filled(string text)
    {
        ConnectionInfo connection = PersonalLoginsSandbox.Connection(text);
        Fill(connection, text);
        return connection;
    }

    private static void Fill(ConnectionInfo connection, string text)
    {
        foreach (string column in Columns)
            typeof(ConnectionInfo).GetProperty(column)!.SetValue(connection, $"{text} {column}");
    }
}
