using System;
using System.Data;
using System.Linq;
using System.Security;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.Terminal;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers;

public class DataTableDeserializerTests
{
    private DataTableDeserializer _deserializer;
    private ICryptographyProvider _cryptographyProvider;

    [SetUp]
    public void Setup()
    {
        _cryptographyProvider = new LegacyRijndaelCryptographyProvider();
    }

    [Test]
    public void WeCanDeserializeATree()
    {
        var model = CreateConnectionTreeModel();
        var dataTable = CreateDataTable(model.RootNodes[0]);
        _deserializer = new DataTableDeserializer(_cryptographyProvider, new SecureString());
        var output = _deserializer.Deserialize(dataTable);
        Assert.That(output.GetRecursiveChildList().Count, Is.EqualTo(model.GetRecursiveChildList().Count));
    }

    [Test]
    public void WeCanDeserializeASingleEntry()
    {
        var dataTable = CreateDataTable(new ConnectionInfo());
        _deserializer = new DataTableDeserializer(_cryptographyProvider, new SecureString());
        var output = _deserializer.Deserialize(dataTable);
        Assert.That(output.GetRecursiveChildList().Count, Is.EqualTo(1));
    }

    [Test]
    public void UnknownLegacyResolutionFallsBackToSmartSize()
    {
        var dataTable = CreateDataTable(new ConnectionInfo());
        dataTable.Rows[0]["Resolution"] = "Res1920x1080";
        _deserializer = new DataTableDeserializer(_cryptographyProvider, new SecureString());
        var output = _deserializer.Deserialize(dataTable);
        var connection = (ConnectionInfo)output.GetRecursiveChildList().First();
        Assert.That(connection.Resolution, Is.EqualTo(RDPResolutions.SmartSize));
    }

    [Test]
    public void ProtocolsAndBrowsersThatWereRemovedAreReplaced()
    {
        var dataTable = CreateDataTable(new ConnectionInfo { Name = "old" });
        dataTable.Rows[0]["Protocol"] = "ICA";
        dataTable.Rows[0]["RenderingEngine"] = "Gecko";
        _deserializer = new DataTableDeserializer(_cryptographyProvider, new SecureString());

        ConnectionInfo connection = _deserializer.Deserialize(dataTable).GetRecursiveChildList().First();

        Assert.That(connection.Name, Is.EqualTo("old"));
        Assert.That(connection.Protocol, Is.EqualTo(HuherkoRemote.Connection.Protocol.ProtocolType.RDP));
        Assert.That(connection.RenderingEngine, Is.EqualTo(HuherkoRemote.Connection.Protocol.Http.HTTPBase.RenderingEngine.EdgeChromium));
    }

    [Test]
    public void NullTerminalBackendUsesDefault()
    {
        var dataTable = CreateDataTable(new ConnectionInfo());
        dataTable.Rows[0]["TerminalBackend"] = DBNull.Value;
        _deserializer = new DataTableDeserializer(_cryptographyProvider, new SecureString());

        var output = _deserializer.Deserialize(dataTable);
        var connection = (ConnectionInfo)output.GetRecursiveChildList().First();

        Assert.That(connection.TerminalBackend, Is.EqualTo(TerminalBackend.PuttyNg));
    }


    [Test]
    public void EveryPropertyIsWrittenAndRead()
    {
        ConnectionInfo saved = ConnectionInfoSamples.WithEveryProperty("Zażółć");
        ConnectionInfo inheriting = ConnectionInfoSamples.WithEveryInheritance();
        SecureString key = "key".ConvertToSecureString();
        var root = new HuherkoRemote.Tree.Root.RootNodeInfo(HuherkoRemote.Tree.Root.RootNodeType.Connection);
        root.AddChild(saved);
        root.AddChild(inheriting);

        DataTable table = new DataTableSerializer(new SaveFilter(), _cryptographyProvider, key).Serialize(root);
        var loaded = new DataTableDeserializer(_cryptographyProvider, key).Deserialize(table).GetRecursiveChildList().ToDictionary(c => c.ConstantID);

        Assert.Multiple(() =>
        {
            ConnectionInfoSamples.AssertSameProperties(saved, loaded[saved.ConstantID]);
            ConnectionInfoSamples.AssertSameInheritance(saved, loaded[saved.ConstantID]);
            ConnectionInfoSamples.AssertSameInheritance(inheriting, loaded[inheriting.ConstantID]);
            foreach (string secret in new[] { "Password", "RDGatewayPassword", "RDGatewayAccessToken", "VNCProxyPassword" })
                Assert.That((string)table.Rows[0][secret], Is.Not.Empty.And.Not.Contain("Zaż"), secret);
        });
    }

    // Rows that no current version has saved yet
    [Test]
    public void NullInTheNewColumnsKeepsTheDefaults()
    {
        ConnectionInfo defaults = new();
        DataTable table = CreateDataTable(new ConnectionInfo());
        foreach (string column in new[] { "Color", "UseRedirectionServerName", "ExternalCredentialProvider", "RDGatewayAccessToken", "NetworkConnectionType", "InheritColor" })
            table.Rows[0][column] = DBNull.Value;

        ConnectionInfo loaded = new DataTableDeserializer(_cryptographyProvider, new SecureString()).Deserialize(table).GetRecursiveChildList().First();

        Assert.That(loaded.UseRedirectionServerName, Is.EqualTo(defaults.UseRedirectionServerName));
        Assert.That(loaded.ExternalCredentialProvider, Is.EqualTo(defaults.ExternalCredentialProvider));
        Assert.That(loaded.NetworkConnectionType, Is.EqualTo(defaults.NetworkConnectionType));
        Assert.That(loaded.Inheritance.Color, Is.False);
    }

    private DataTable CreateDataTable(ConnectionInfo tableContent)
    {
        var serializer = new DataTableSerializer(new SaveFilter(), _cryptographyProvider, new SecureString());
        return serializer.Serialize(tableContent);
    }

    private ConnectionTreeModel CreateConnectionTreeModel()
    {
        var builder = new ConnectionTreeModelBuilder();
        return builder.Build();
    }
}