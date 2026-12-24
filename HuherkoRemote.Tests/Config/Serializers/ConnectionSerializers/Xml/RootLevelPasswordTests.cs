using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

// Nothing is inherited from the root, so a connection or folder directly below it uses its own password
// even when its password is marked as inherited. Saving has to keep that password.
public class RootLevelPasswordTests
{
    private const string OwnPassword = "synthetic-own-password";
    private const string FolderPassword = "synthetic-folder-password";

    [TestCase(false)]
    [TestCase(true)]
    public void APasswordDirectlyBelowTheRootSurvivesSaving(bool format30)
    {
        ConnectionInfo connection = Create<ConnectionInfo>("connection", OwnPassword);
        ContainerInfo folder = Create<ContainerInfo>("folder", FolderPassword);
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(connection);
        root.AddChild(folder);
        Assert.That(connection.Password, Is.EqualTo(OwnPassword), "The connection uses its own password.");

        ConnectionTreeModel loaded = new XmlConnectionsDeserializer().Deserialize(Save(root, format30), import: true);

        Assert.That(Find(loaded, "connection").Password, Is.EqualTo(OwnPassword));
        Assert.That(Find(loaded, "connection").Inheritance.Password, Is.True);
        Assert.That(Find(loaded, "folder").Password, Is.EqualTo(FolderPassword));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AnInheritedPasswordIsNotCopiedIntoTheConnection(bool format30)
    {
        ContainerInfo folder = Create<ContainerInfo>("folder", FolderPassword);
        ConnectionInfo connection = Create<ConnectionInfo>("connection", OwnPassword);
        folder.AddChild(connection);
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(folder);

        string xml = Save(root, format30);

        XElement saved = XDocument.Parse(xml).Descendants("Node").Single(node => node.Attribute("Name")?.Value == "connection");
        Assert.That(saved.Attribute("Password")?.Value, Is.Empty);
        ConnectionTreeModel loaded = new XmlConnectionsDeserializer().Deserialize(xml, import: true);
        Assert.That(Find(loaded, "connection").Password, Is.EqualTo(FolderPassword));
    }

    private static T Create<T>(string name, string password) where T : ConnectionInfo, new()
    {
        T node = new() { Name = name, Password = password };
        node.Inheritance.TurnOffInheritanceCompletely();
        node.Inheritance.Password = true;
        return node;
    }

    private static ConnectionInfo Find(ConnectionTreeModel model, string name) =>
        model.GetRecursiveChildList().Single(node => node.Name == name);

    private static string Save(RootNodeInfo root, bool format30)
    {
        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        ICryptographyProvider provider = format30
            ? new CryptoProviderFactory(BlockCipherEngines.AES, BlockCipherModes.GCM).BuildWithKeyDerivedOnce(RandomNumberGenerator.GetBytes(16), 600_000)
            : new AeadCryptographyProvider();
        return new XmlConnectionSerializerFactory().Build(provider, model).Serialize(root);
    }
}
