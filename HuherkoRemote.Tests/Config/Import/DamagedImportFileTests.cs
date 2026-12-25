using System;
using System.IO;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Tree;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Import;

// A file of another program that is damaged or incomplete: what can be read is imported, what cannot is named,
// and nothing disappears without a word.
public class DamagedImportFileTests
{
    private static string[] Names(ConnectionTreeModel model) =>
        model.GetRecursiveChildList().Select(node => node.Name).ToArray();

    [TestCase("<other />")]
    [TestCase("<configuration />")]
    [TestCase("<configuration><root name=\"a\" expanded=\"True\" /></configuration>")]
    [TestCase("<configuration><root type=\"database\" name=\"a\"><container name=\"b\" /></root></configuration>")]
    [TestCase("<configuration><root type=\"database\" name=\"a\"><connection /></root></configuration>")]
    [TestCase("<configuration><root type=\"database\" name=\"a\"><connection type=\"PuTTY\" /></root></configuration>")]
    public void PuttyConnectionManagerFileThatIsNotOneIsRefused(string xml)
    {
        Assert.That(() => new PuttyConnectionManagerDeserializer().Deserialize(xml), Throws.TypeOf<FileFormatException>());
    }

    [Test]
    public void PuttyConnectionManagerConnectionNeedsOnlyAProtocol()
    {
        ConnectionTreeModel model = new PuttyConnectionManagerDeserializer().Deserialize(
            """
            <configuration><root type="database"><connection type="PuTTY"><connection_info>
            <name>srv</name><protocol>Telnet</protocol></connection_info></connection></root></configuration>
            """);

        ConnectionInfo connection = model.GetRecursiveChildList().Single(node => node.Name == "srv");
        Assert.That((connection.Port, connection.Hostname, connection.Username), Is.EqualTo((23, "", "")));
    }

    [TestCase("<RDCMan schemaVersion=\"3\" programVersion=\"2.7\" />")]
    [TestCase("<RDCMan schemaVersion=\"3\" programVersion=\"x\"><file /></RDCMan>")]
    [TestCase("<RDCMan schemaVersion=\"3\" programVersion=\"-1.0\"><file /></RDCMan>")]
    [TestCase("<RDCMan schemaVersion=\"1\"><version>2.2</version><file /></RDCMan>")]
    [TestCase("<RDCMan schemaVersion=\"1\"><version /><file /></RDCMan>")]
    public void RdcManFileThatIsNotCompleteIsRefused(string xml)
    {
        Assert.That(() => new RemoteDesktopConnectionManagerDeserializer().Deserialize(xml), Throws.TypeOf<FileFormatException>());
    }

    [Test]
    public void SecureCrtFileWithoutSessionsIsRefused()
    {
        Assert.That(() => new SecureCRTFileDeserializer().Deserialize("<VanDyke><key name=\"Global\" /></VanDyke>"),
                    Throws.TypeOf<FileFormatException>());
    }

    [Test]
    public void SecureCrtSessionsAreImportedWithDefaultsAndLeftOutOnesAreNamed()
    {
        string unknown = "serial" + Guid.NewGuid().ToString("N");
        ConnectionTreeModel model = new SecureCRTFileDeserializer().Deserialize(
            $"""
            <VanDyke><key name="Sessions"><dword name="Setting">1</dword><key name="Folder">
              <key name="srv"><string name="Hostname">srv.example</string><string name="Protocol Name">SSH2</string></key>
              <key name="{unknown}"><string name="Hostname">x</string><string name="Protocol Name">Serial</string></key>
            </key></key></VanDyke>
            """);

        Assert.That(Names(model), Is.EqualTo(new[] { "Sessions", "Folder", "srv" }));
        ConnectionInfo connection = model.GetRecursiveChildList().Last();
        Assert.That((connection.Protocol, connection.Port, connection.Description), Is.EqualTo((ProtocolType.SSH2, 22, "")));
        IMessage message = Runtime.MessageCollector.Messages.Single(m => m.Text.Contains(unknown));
        Assert.That(message.OnlyLog, Is.False);
    }

    [Test]
    public void RoyalTsFoldersThatContainEachOtherAndObjectsWithoutAnIdAreKept()
    {
        ConnectionTreeModel model = new RoyalTsDocumentDeserializer().Deserialize(
            """
            <RTSZDocument>
              <RoyalFolder><ID>a</ID><ParentID>b</ParentID><Name>A</Name></RoyalFolder>
              <RoyalFolder><ID>b</ID><ParentID>a</ParentID><Name>B</Name></RoyalFolder>
              <RoyalFolder><ID>c</ID><ParentID>c</ParentID><Name>C</Name></RoyalFolder>
              <RoyalSSHConnection><ParentID>a</ParentID><Name>srv</Name><URI>srv.example</URI></RoyalSSHConnection>
            </RTSZDocument>
            """);

        Assert.That(Names(model), Is.EquivalentTo(new[] { "A", "B", "C", "srv" }));
        ConnectionInfo connection = model.GetRecursiveChildList().Single(node => node.Name == "srv");
        Assert.That(connection.Parent.Name, Is.EqualTo("A"));
    }

    [Test]
    public void CsvFoldersThatContainEachOtherAreKept()
    {
        ConnectionTreeModel model = new CsvConnectionsDeserializerNativeFormat().Deserialize(
            "Name;Id;Parent;NodeType\r\nA;a;b;Container\r\nB;b;a;Container\r\nC;c;c;Container\r\nsrv;d;a;Connection\r\n");

        Assert.That(Names(model), Is.EquivalentTo(new[] { "A", "B", "C", "srv" }));
        Assert.That(model.RootNodes.Single().Children.OfType<ContainerInfo>().Count(), Is.EqualTo(2));
    }

    [TestCase("Name;Id;Parent;NodeType\r\nA;a;;Container\r\nB;b\r\n")]
    [TestCase("Name;Id;NodeType\r\nA;a;Container\r\n")]
    public void CsvEntryThatIsNotCompleteIsNamed(string csv)
    {
        Assert.That(() => new CsvConnectionsDeserializerNativeFormat().Deserialize(csv), Throws.TypeOf<FormatException>());
    }
}
