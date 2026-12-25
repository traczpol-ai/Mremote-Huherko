using System;
using System.IO;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv.RemoteDesktopManager;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Tree;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Csv;

public class CsvConnectionsDeserializerRdmFormatTests
{
    private const string Header = "Host,ConnectionType,Port,Name,Description,Group,CredentialUserName,CredentialDomain,CredentialPassword\r\n";
    private const string Rdp = "RDP (Microsoft Remote Desktop)";

    private CsvConnectionsDeserializerRdmFormat _deserializer;

    [SetUp]
    public void SetUp() => _deserializer = new CsvConnectionsDeserializerRdmFormat();

    private static string Row(string name, string group, string description = "") =>
        $"{name}.example,{Rdp},,{name},{description},{group},jan,FIRMA,secret\r\n";

    // Every folder and connection as a path from the root, in the order of the tree.
    private static string[] Paths(ConnectionTreeModel model)
    {
        return model.RootNodes.SelectMany(root => PathsOf(root, "")).ToArray();

        static System.Collections.Generic.IEnumerable<string> PathsOf(ConnectionInfo node, string parent)
        {
            string path = parent + node.Name;
            return node is ContainerInfo folder
                ? folder.Children.SelectMany(child => PathsOf(child, path + "\\")).Prepend(path + "\\")
                : [path];
        }
    }

    [Test]
    public void ConnectionsLandInTheirGroups()
    {
        string csv = Header + Row("one", "Servers") + Row("two", @"A\B\C") + Row("three", @"A\B") + Row("four", @"A\C") +
                     Row("five", @"X\X") + Row("six", "") + Row("seven", @"A\B\C");

        Assert.That(Paths(_deserializer.Deserialize(csv)), Is.EqualTo(new[]
        {
            @"Servers\", @"Servers\one",
            @"A\", @"A\B\", @"A\B\C\", @"A\B\C\two", @"A\B\C\seven", @"A\B\three", @"A\C\", @"A\C\four",
            @"X\", @"X\X\", @"X\X\five",
            @"Unsorted\", @"Unsorted\six"
        }));
        Assert.That(_deserializer.SkippedEntries, Is.Empty);
    }

    [Test]
    public void FoldersOfTwoImportsHaveDifferentIds()
    {
        string csv = Header + Row("one", @"A\B");
        ContainerInfo first = _deserializer.Deserialize(csv).RootNodes.Single();
        ContainerInfo second = new CsvConnectionsDeserializerRdmFormat().Deserialize(csv).RootNodes.Single();

        Assert.That(first.ConstantID, Is.Not.EqualTo(second.ConstantID));
    }

    [Test]
    public void QuotedFieldsKeepCommasQuotesAndLineBreaks()
    {
        string csv = Header + "srv.example,SSH Shell,2222,\"Name, 1\",\"first \"\"line\"\"\r\nsecond, line\",\"Group, one\",jan,,\"a,b\"\r\n" +
                     Row("next", "Servers");

        ConnectionTreeModel model = _deserializer.Deserialize(csv);

        ConnectionInfo connection = model.RootNodes[0].Children.Single();
        Assert.Multiple(() =>
        {
            Assert.That(model.RootNodes[0].Name, Is.EqualTo("Group, one"));
            Assert.That(connection.Name, Is.EqualTo("Name, 1"));
            Assert.That(connection.Description, Is.EqualTo("first \"line\"\r\nsecond, line"));
            Assert.That(connection.Password, Is.EqualTo("a,b"));
            Assert.That(connection.Hostname, Is.EqualTo("srv.example"));
            Assert.That(connection.Port, Is.EqualTo(2222));
            Assert.That(connection.Protocol, Is.EqualTo(ProtocolType.SSH2));
            Assert.That(model.RootNodes[1].Children.Single().Port, Is.EqualTo(3389));
            Assert.That(_deserializer.SkippedEntries, Is.Empty);
        });
    }

    [Test]
    public void EntriesThatCannotBeImportedAreReported()
    {
        string csv = Header + Row("one", "Servers") +
                     $",{Rdp},,NoHost,,Servers,jan,,secret\r\n" +
                     "web.example,Web Browser,,Page,,Servers,jan,,secret\r\n" +
                     $"short.example,{Rdp},,Short\r\n";

        Assert.That(Paths(_deserializer.Deserialize(csv)), Is.EqualTo(new[] { @"Servers\", @"Servers\one" }));
        Assert.That(_deserializer.SkippedEntries, Has.Count.EqualTo(3));
        Assert.That(_deserializer.SkippedEntries[0], Does.StartWith("#2 NoHost"));
        Assert.That(_deserializer.SkippedEntries[1], Does.StartWith("#3 Page").And.Contain("Web Browser"));
        Assert.That(_deserializer.SkippedEntries[2], Does.StartWith("#4"));
        Assert.That(_deserializer.SkippedEntries, Has.None.Contains("secret"));
    }

    [TestCase("")]
    [TestCase("Name;Host;ConnectionType\r\n")]
    [TestCase("Host,Name\r\nsrv.example,one\r\n")]
    [TestCase("Host,ConnectionType\r\nsrv.example,\"SSH Shell\r\nsrv2.example,SSH Shell\r\n")]
    public void FileThatIsNotReadableIsAnErrorAndNotAnEmptyImport(string csv)
    {
        Assert.That(() => _deserializer.Deserialize(csv), Throws.TypeOf<FormatException>());
    }

    [Test]
    public void ColumnsThatAreNotNeededMayBeMissing()
    {
        ConnectionTreeModel model = _deserializer.Deserialize("Name,Host,ConnectionType\r\none,srv.example,SSH Shell\r\n");

        Assert.That(Paths(model), Is.EqualTo(new[] { @"Unsorted\", @"Unsorted\one" }));
        Assert.That(model.RootNodes[0].Children[0].Port, Is.EqualTo(22));
    }

    [Test]
    public void ImporterTellsWhatWasLeftOut()
    {
        string marker = "rdm" + Guid.NewGuid().ToString("N");
        string file = Path.Combine(Path.GetTempPath(), marker + ".csv");
        ContainerInfo destination = new();
        try
        {
            File.WriteAllText(file, Header + Row("one", "Servers") + $"web.example,Web Browser,,{marker},,Servers,,,\r\n");
            new RemoteDesktopManagerImporter().Import(file, destination);
        }
        finally
        {
            File.Delete(file);
        }

        ContainerInfo imported = (ContainerInfo)destination.Children.Single();
        Assert.That(((ContainerInfo)imported.Children.Single()).Children.Single().Name, Is.EqualTo("one"));
        IMessage message = Runtime.MessageCollector.Messages.Single(m => m.Text.Contains(marker));
        Assert.That(message.Class, Is.EqualTo(MessageClass.WarningMsg));
        Assert.That(message.OnlyLog, Is.False);
    }
}
