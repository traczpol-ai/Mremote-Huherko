using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Threading;
using ExternalConnectors.AWS;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Forms.OptionsPages;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection;

/// <summary>The AWS region of a connection: its list, the default one in the options and how it is saved.</summary>
[NonParallelizable]
public class Ec2RegionTests
{
    [Test]
    public void EveryRegionOfTheListHasANameInBothLanguages()
    {
        Assert.That(AwsRegions.Known.Select(region => region.Code), Is.Unique);
        Assert.Multiple(() =>
        {
            foreach ((string code, string place) in AwsRegions.Known)
            {
                Assert.That(AwsRegions.IsCode(code), Is.True, code);
                string name = "AwsRegion_" + code.Replace('-', '_');
                Assert.That(Language.ResourceManager.GetString(name, CultureInfo.InvariantCulture), Is.EqualTo(place), code);
                Assert.That(Language.ResourceManager.GetResourceSet(new CultureInfo("pl"), true, false)?.GetString(name), Is.Not.Null.And.Not.Empty, code);
                Assert.That(AwsRegions.Parse(AwsRegions.Describe(code, (_, text) => text)), Is.EqualTo(code));
            }
        });
    }

    [Test]
    public void ThePropertyGridShowsTheTextAndStoresTheCode()
    {
        ConnectionInfo connection = new();
        PropertyDescriptor property = new PluginConnectionPropertyDescriptor(new ConnectionPropertyDefinition
        {
            Key = LegacyPluginDataMigrator.AwsRegionKey, Category = "AWS", DisplayName = "EC2 region",
            Choices = [new PluginPropertyChoice("", "Default"), new PluginPropertyChoice("eu-west-1", "eu-west-1 – Europe (Ireland)")]
        });
        TypeConverter converter = property.Converter;

        Assert.That(converter.GetStandardValues()!.Cast<string>().Select(value => converter.ConvertToString(value)),
            Is.EqualTo(new[] { "Default", "eu-west-1 – Europe (Ireland)" }));
        Assert.That(converter.GetStandardValuesExclusive(), Is.False);

        Assert.That(Entered("eu-west-1 – Europe (Ireland)"), Is.EqualTo("eu-west-1"));
        Assert.That(Entered(" xx-newplace-1 "), Is.EqualTo("xx-newplace-1"));
        Assert.That(converter.ConvertToString(property.GetValue(connection)), Is.EqualTo("xx-newplace-1"));
        Assert.That(Entered("Default"), Is.Empty);
        Assert.That(connection.TryGetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey, out _), Is.False);

        string Entered(string text)
        {
            property.SetValue(connection, converter.ConvertFromString(text));
            return connection.GetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey);
        }
    }

    [TestCase("ap-southeast-6")]
    [TestCase("")]
    public void TheRegionIsSavedInEveryFormat(string region)
    {
        ConnectionInfo connection = new() { Name = "server", EC2InstanceId = "i-1", EC2Region = "us-east-1" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        LegacyPluginDataMigrator.Migrate(connection);
        Assert.That(connection.GetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey), Is.EqualTo("us-east-1"), "moved from an earlier version");
        connection.SetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey, region);
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(connection);
        ConnectionTreeModel model = new();
        model.AddRootNode(root);

        string xml = new XmlConnectionSerializerFactory().Build(new AeadCryptographyProvider(), model).Serialize(root);
        string csv = new CsvConnectionsSerializerNativeFormat(new SaveFilter(), Substitute.For<ICredentialRepositoryList>()).Serialize(root);
        LegacyRijndaelCryptographyProvider cryptography = new();
        System.Data.DataTable table = new DataTableSerializer(new SaveFilter(), cryptography, new SecureString()).Serialize(root);

        Assert.Multiple(() =>
        {
            Assert.That(Loaded(new XmlConnectionsDeserializer().Deserialize(xml)), Is.EqualTo(region), "XML");
            Assert.That(Loaded(new CsvConnectionsDeserializerNativeFormat().Deserialize(csv)), Is.EqualTo(region), "CSV");
            Assert.That(Loaded(new DataTableDeserializer(cryptography, new SecureString()).Deserialize(table)), Is.EqualTo(region), "SQL");
        });

        static string Loaded(ConnectionTreeModel loaded) => loaded.GetRecursiveChildList().Single(node => node.Name == "server")
            .GetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey);
    }

    [TestCase("us-west-2 – US West (Oregon)", "us-west-2")]
    [TestCase("XX-newplace-1", "xx-newplace-1")]
    [TestCase("", "eu-central-1")]
    [TestCase("not a region", "eu-west-1")] // refused, the saved one stays
    [Apartment(ApartmentState.STA)]
    public void TheDefaultRegionIsSetInTheOptions(string entered, string expected)
    {
        string setting = Settings.Default.ConDefaultEC2Region;
        string ofDefaultConnection = DefaultConnectionInfo.Instance.EC2Region;
        Func<string> configured = AwsRegions.ConfiguredDefault;
        try
        {
            ConnectorQuestions.Register();
            Settings.Default.ConDefaultEC2Region = "eu-west-1";
            using (ConnectionsPage page = new())
            {
                page.LoadSettings();
                Assert.That(page.cboAwsRegion.Text, Does.StartWith("eu-west-1 – "));
                page.cboAwsRegion.Text = entered;
                page.SaveSettings();
            }

            using ConnectionsPage reopened = new();
            reopened.LoadSettings();
            Assert.Multiple(() =>
            {
                Assert.That(AwsRegions.Default, Is.EqualTo(expected));
                Assert.That(DefaultConnectionInfo.Instance.EC2Region, Is.EqualTo(entered == "not a region" ? ofDefaultConnection : expected));
                Assert.That(AwsRegions.Parse(reopened.cboAwsRegion.Text), Is.EqualTo(expected));
            });
        }
        finally
        {
            Settings.Default.ConDefaultEC2Region = setting;
            DefaultConnectionInfo.Instance.EC2Region = ofDefaultConnection;
            AwsRegions.ConfiguredDefault = configured;
            FrmMain.Default.tmrAutoSave.Enabled = false;
        }
    }
}
