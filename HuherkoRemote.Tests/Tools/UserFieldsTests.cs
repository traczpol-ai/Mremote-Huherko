using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Credential;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools;

public class UserFieldsTests
{
    private const string Sample = "Site=Oslo\r\nMount=\"/srv/data;ro\"";

    [TestCase(null, "")]
    [TestCase("", "")]
    [TestCase("a=1", "a:1")]
    [TestCase("a=1;b=2", "a:1|b:2")]
    [TestCase(" a = 1 \r\n\r\n b=2\n", "a:1|b:2")]
    [TestCase("a=x=y", "a:x=y")]
    [TestCase("a=", "a:")]
    [TestCase("a=\"1;2\";b=3", "a:1;2|b:3")]
    [TestCase("a=\"say \"\"hi\"\"\" ;b=3", "a:say \"hi\"|b:3")]
    [TestCase("a=\"\"", "a:")]
    [TestCase("a=\"b\" c;d=1", "a:\"b\" c|d:1")]
    [TestCase("a=\"open;b=1", "a:\"open|b:1")]
    [TestCase("a=\"x\"\"", "a:\"x\"\"")]
    [TestCase("text;1a=1;-b=1;c d=1;ż=1;=1;ok_1=1", "ok_1:1")]
    public void FieldsAreRead(string text, string expected) =>
        Assert.That(string.Join('|', UserFields.Read(text).Select(field => $"{field.Name}:{field.Value}")), Is.EqualTo(expected));

    [Test]
    public void AFieldIsAVariableForExternalTools()
    {
        ExternalToolArgumentParser parser = new(new ConnectionInfo { UserFields = "AssetTag=4711;assettag=second;Args=a b" });

        Assert.That(parser.ParseArguments("-t %ASSETTAG% %!AssetTag% %Unknown_1%"), Is.EqualTo("-t 4711 4711 %Unknown_1%"));
        // The value stays one argument, as with every other variable.
        Assert.That(parser.ParseToArgumentList("-t \"%Args%\"", line => ExternalToolArgumentParser.SplitAsWindows(line).ToList()), Is.EqualTo(new[] { "-t", "a b" }));
    }

    [Test]
    public void AFieldTakesNoNameThatHasAMeaningAlready()
    {
        ExternalToolArgumentParser parser = new(new ConnectionInfo { Hostname = "host", UserFields = "hostname=other;ComSpec=other.exe" });

        Assert.That(parser.ParseArguments("%HOSTNAME%"), Is.EqualTo("host"));
        Assert.That(parser.ParseArguments("%!COMSPEC%"), Is.EqualTo(Environment.GetEnvironmentVariable("ComSpec")));
    }

    [Test]
    public void AConnectionInheritsTheFieldsOfItsFolder()
    {
        ContainerInfo folder = new() { UserFields = Sample };
        ConnectionInfo connection = new() { UserFields = "Site=Bergen" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        folder.AddChild(connection);
        Assert.That(new ExternalToolArgumentParser(connection).ParseArguments("%Site%"), Is.EqualTo("Bergen"));

        connection.Inheritance.UserFields = true;
        Assert.That(new ExternalToolArgumentParser(connection).ParseArguments("%Site%"), Is.EqualTo("Oslo"));
    }

    [Test]
    public void AFileAndAnExportKeepThem([Values] bool isCsv)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        ConnectionInfo connection = new() { Name = "with", UserFields = Sample };
        connection.Inheritance.TurnOffInheritanceCompletely();
        connection.Inheritance.UserFields = true;
        ConnectionInfo without = new() { Name = "without" };
        without.Inheritance.TurnOffInheritanceCompletely();
        root.AddChild(connection);
        root.AddChild(without);
        ConnectionTreeModel model = new();
        model.AddRootNode(root);

        ConnectionTreeModel read;
        if (isCsv)
        {
            string csv = new CsvConnectionsSerializerNativeFormat(new SaveFilter(), Substitute.For<ICredentialRepositoryList>()).Serialize(model);
            read = new CsvConnectionsDeserializerNativeFormat().Deserialize(csv);
        }
        else
        {
            using DerivedKeyCryptographyProvider provider = new(DerivedKeyCryptographyProvider.NewSalt());
            using SecureString key = root.PasswordString.ConvertToSecureString();
            string xml = new XmlConnectionsSerializer(provider, new XmlConnectionNodeSerializer30(provider, key, new SaveFilter())).Serialize(model);
            read = new XmlConnectionsDeserializer().Deserialize(xml);
        }

        Dictionary<string, ConnectionInfo> connections = read.GetRecursiveChildList().ToDictionary(info => info.Name);
        Assert.That(connections["with"].Inheritance.UserFields, Is.True);
        connections["with"].Inheritance.UserFields = false;
        Assert.That(connections["with"].UserFields, Is.EqualTo(Sample));
        Assert.That((connections["without"].UserFields, connections["without"].Inheritance.UserFields), Is.EqualTo(("", false)));
    }
}
