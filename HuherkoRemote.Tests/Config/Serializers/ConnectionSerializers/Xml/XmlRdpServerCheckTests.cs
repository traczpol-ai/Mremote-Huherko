using System.Linq;
using System.Xml.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Messages;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

/// <summary>A connection that does not say how the RDP server is checked is not opened without any check.</summary>
[NonParallelizable]
public class XmlRdpServerCheckTests
{
    private const string Level = "RDPAuthenticationLevel", CredSsp = "UseCredSsp";

    [SetUp]
    [TearDown]
    public void ClearMessages() => Runtime.MessageCollector.ClearMessages();

    [TestCase(null, null)]
    [TestCase("", "")]
    [TestCase("unknown", "yes")]
    [TestCase("7", "1")]
    public void WithoutAValidValueTheSafeOneIsUsedAndReported(string level, string credSsp)
    {
        ConnectionInfo loaded = Load(level, credSsp);

        Assert.That(loaded.RDPAuthenticationLevel, Is.EqualTo(AuthenticationLevel.WarnOnFailedAuth));
        Assert.That(loaded.UseCredSsp, Is.True);
        Assert.That(Warnings(), Is.EqualTo(1));
    }

    [TestCase(AuthenticationLevel.NoAuth, false)]
    [TestCase(AuthenticationLevel.AuthRequired, true)]
    [TestCase(AuthenticationLevel.WarnOnFailedAuth, false)]
    public void TheChoiceOfTheUserIsKept(AuthenticationLevel level, bool credSsp)
    {
        ConnectionInfo loaded = Load(level.ToString(), credSsp.ToString());

        Assert.That(loaded.RDPAuthenticationLevel, Is.EqualTo(level));
        Assert.That(loaded.UseCredSsp, Is.EqualTo(credSsp));
        Assert.That(Warnings(), Is.Zero);
    }

    [Test]
    public void OtherProtocolsAreNotReported()
    {
        Load(null, null, ProtocolType.SSH2);

        Assert.That(Warnings(), Is.Zero);
    }

    private static ConnectionInfo Load(string level, string credSsp, ProtocolType protocol = ProtocolType.RDP)
    {
        ConnectionInfo connection = new() { Name = "connection", Protocol = protocol };
        connection.Inheritance.TurnOffInheritanceCompletely();
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(connection);
        ConnectionTreeModel tree = new();
        tree.AddRootNode(root);
        string saved = new XmlConnectionSerializerFactory().Build(new AeadCryptographyProvider(), tree).Serialize(root);

        XDocument document = XDocument.Parse(saved);
        XElement node = document.Descendants("Node").Single();
        Assert.That(node.Attribute(Level), Is.Not.Null, "The program itself always writes the value.");
        Assert.That(node.Attribute(CredSsp), Is.Not.Null, "The program itself always writes the value.");
        node.SetAttributeValue(Level, level);
        node.SetAttributeValue(CredSsp, credSsp);
        // Without the declaration it would be taken for a file that is encrypted as a whole.
        return new XmlConnectionsDeserializer().Deserialize($"{document.Declaration}{document}", import: true).GetRecursiveChildList()
            .Single(info => info.Name == "connection");
    }

    private static int Warnings() => Runtime.MessageCollector.Messages.Count(message =>
        message.Class == MessageClass.WarningMsg && message.Text.Contains("RDPAuthenticationLevel"));
}
