using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

// What the loader leaves out, the next save takes out of the file. So a file is loaded whole or not at all.
public class XmlConnectionsDeserializerDamagedTreeTests
{
    // The Protected value of the v2.6 test files: password "mR3m", AES-GCM, 1000 iterations.
    private const string RootAttributes =
        """
        Name="Connections" Export="False" EncryptionEngine="AES" BlockCipherMode="GCM" KdfIterations="1000"
        FullFileEncryption="False" ConfVersion="2.9"
        Protected="8LmIO3+MWBY0zTmfjfOEdCGxhTAwnlohb1veTGNZFt6lAYvY2UOzWyjVzkx6V93smpbP0ZOuexN15u7rvwJEjawC"
        """;

    private static ConnectionTreeModel Load(string nodes)
    {
        string xml = $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Connections {RootAttributes}>{nodes}</Connections>";
        return new XmlConnectionsDeserializer(() => "mR3m".ConvertToSecureString()).Deserialize(xml, true);
    }

    [TestCase("<Node Name=\"Folder\" Type=\"Contaner\"><Node Name=\"Inside\" Type=\"Connection\" /></Node>")]
    [TestCase("<Node Name=\"Folder\" Type=\"7\"><Node Name=\"Inside\" Type=\"Connection\" /></Node>")]
    [TestCase("<Node Name=\"Folder\"><Node Name=\"Inside\" Type=\"Connection\" /></Node>")]
    [TestCase("<Node Name=\"Folder\" Type=\"Connection\"><Node Name=\"Inside\" Type=\"Connection\" /></Node>")]
    [TestCase("text<Node Name=\"First\" Type=\"Connection\" />")]
    [TestCase("<Node Name=\"Folder\" Type=\"Container\">text</Node>")]
    public void ATreeThatWouldLoseEntriesIsNotLoaded(string nodes)
    {
        Assert.That(() => Load(nodes), Throws.TypeOf<ConnectionFileFormatException>());
    }

    [TestCase("KdfIterations=\"x\"")]
    [TestCase("KdfIterations=\"999\"")]
    [TestCase("")]
    public void AFileWithoutAUsableNumberOfIterationsIsRefusedWithAReason(string attribute)
    {
        string xml = $"<?xml version=\"1.0\" encoding=\"utf-8\"?><Connections {RootAttributes.Replace("KdfIterations=\"1000\"", attribute)} />";

        Assert.That(() => new XmlConnectionsDeserializer(() => "mR3m".ConvertToSecureString()).Deserialize(xml, true),
                    Throws.TypeOf<ConnectionFileFormatException>().With.Message.Contains("KdfIterations"));
    }

    [Test]
    public void AnEntryThatDoesNotBelongInTheFileIsReported()
    {
        string name = "putty" + Guid.NewGuid().ToString("N");

        ConnectionTreeModel model = Load($"<Node Name=\"{name}\" Type=\"PuttySession\" /><Node Name=\"First\" Type=\"Connection\" />");

        Assert.That(model.GetRecursiveChildList().Select(node => node.Name), Is.EqualTo(new[] { "First" }));
        IMessage message = Runtime.MessageCollector.Messages.Single(m => m.Text.Contains(name));
        Assert.That((message.Class, message.OnlyLog), Is.EqualTo((MessageClass.WarningMsg, false)));
    }

    [Test]
    public void ASettingOfAPluginOnAFolderDoesNotBecomeAConnection()
    {
        ConnectionTreeModel model = Load(
            """
            <Node Name="Folder" Type="Container"><PluginData>{"plugin.key":"value"}</PluginData><Node Name="Inside" Type="Connection" /></Node>
            """.Trim());

        ContainerInfo folder = (ContainerInfo)model.RootNodes.Single().Children.Single();
        Assert.That(folder.Children.Select(node => node.Name), Is.EqualTo(new[] { "Inside" }));
        Assert.That(folder.PluginProperties, Is.EqualTo(new Dictionary<string, string> { ["plugin.key"] = "value" }));
    }

    [Test]
    public void FoldersMayBeNestedDeeplyButNotWithoutALimit()
    {
        Assert.That(Load(Nested(200)).GetRecursiveChildList().Count(), Is.EqualTo(200));
        // Without the limit, this overflows the stack and ends the process.
        Assert.That(() => Load(Nested(100_000)), Throws.TypeOf<XmlException>());
    }

    private static string Nested(int depth)
    {
        StringBuilder xml = new();
        for (int i = 0; i < depth; i++) xml.Append("<Node Name=\"f\" Type=\"Container\">");
        for (int i = 0; i < depth; i++) xml.Append("</Node>");
        return xml.ToString();
    }
}
