using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Threading;
using System.Windows.Forms;
using ExternalConnectors.AWS;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Config.Settings.Store;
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
    public void ThePropertyGridOffersOnlyTheListAndStoresTheCode()
    {
        ConnectionInfo connection = new();
        PropertyDescriptor property = RegionProperty();
        TypeConverter converter = property.Converter;
        Context context = new(connection);

        Assert.That(converter.GetStandardValuesExclusive(context), Is.True);
        Assert.That(Offered(converter, context), Is.EqualTo(new[] { "Default", "eu-west-1 – Europe (Ireland)" }));

        property.SetValue(connection, converter.ConvertFromString(context, "eu-west-1 – Europe (Ireland)"));
        Assert.That(Stored(connection), Is.EqualTo("eu-west-1"));
        Assert.That(() => converter.ConvertFromString(context, "xx-newplace-1"), Throws.TypeOf<NotSupportedException>());

        property.SetValue(connection, converter.ConvertFromString(context, "Default"));
        Assert.That(connection.TryGetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey, out _), Is.False);
    }

    // From an old file or a shared database, or the user removed it from the list.
    [Test]
    public void ARegionThatIsNotOnTheListStaysInTheConnectionAsOther()
    {
        ConnectionInfo connection = new();
        connection.SetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey, "xx-Removed-1");
        PropertyDescriptor property = RegionProperty();
        Context context = new(connection);

        Assert.That(property.Converter.ConvertToString(context, property.GetValue(connection)), Is.EqualTo("xx-Removed-1 – other"));
        Assert.That(Offered(property.Converter, context), Is.EqualTo(new[] { "Default", "eu-west-1 – Europe (Ireland)", "xx-Removed-1 – other" }));

        property.SetValue(connection, property.Converter.ConvertFromString(context, "xx-Removed-1 – other"));
        Assert.That(Stored(connection), Is.EqualTo("xx-Removed-1"));
        Assert.That(Offered(property.Converter, new Context(new ConnectionInfo())), Has.None.Contain("Removed"), "on the list of another connection");
    }

    [Test]
    public void TheRegionsOfTheUserAreReadFromOneSetting()
    {
        (string, string)[] regions = [("xx-newplace-1", "Town = a; b"), ("xx-newplace-2", "")];

        Assert.That(AwsRegions.ReadCustom(AwsRegions.WriteCustom(regions)), Is.EqualTo(new[] { ("xx-newplace-1", "Town = a, b"), ("xx-newplace-2", "") }));
        Assert.That(AwsRegions.ReadCustom("XX-Newplace-1=a;xx-newplace-1=twice;eu-central-1=known;example.com/;;"), Is.EqualTo(new[] { ("xx-newplace-1", "a") }));
        Assert.That(AwsRegions.ReadCustom(null), Is.Empty);
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void TheDialogAddsOnlyNewRegionsWithAValidCode()
    {
        using FrmAwsRegions dialog = new([("xx-old-1", "")]);

        Enter("example.com/", "");
        Assert.That(dialog.lblError.Text, Does.Contain("example.com/"));
        Enter("eu-central-1", "");
        Assert.That(dialog.lblError.Text, Does.Contain("eu-central-1"));
        Enter("xx-old-1", "again");
        Assert.That(dialog.Regions, Is.EqualTo(new[] { ("xx-old-1", "") }));

        Enter(" XX-new-1 ", " New place ");
        Assert.That(dialog.lblError.Text, Is.Empty);
        Assert.That(dialog.lstRegions.Items, Is.EqualTo(new[] { "xx-old-1", "xx-new-1 – New place" }));

        dialog.lstRegions.SelectedIndex = 0;
        dialog.RemoveRegion();
        Assert.That(dialog.Regions, Is.EqualTo(new[] { ("xx-new-1", "New place") }));

        void Enter(string code, string name)
        {
            (dialog.txtCode.Text, dialog.txtName.Text) = (code, name);
            dialog.AddRegion();
        }
    }

    // The settings of the program go to a newer version and to the settings database by this class.
    [Test]
    public void TheRegionsOfTheUserAreCarriedOverWithTheOtherSettings()
    {
        string before = Settings.Default.CustomAwsRegions;
        try
        {
            Settings.Default.CustomAwsRegions = "xx-newplace-1=New place";
            ISettingsStore store = Substitute.For<ISettingsStore>();

            LegacySettingsMigrator.MigrateAll(store);

            store.Received(1).Set<string>("Settings", "CustomAwsRegions", "xx-newplace-1=New place");
        }
        finally
        {
            Settings.Default.CustomAwsRegions = before;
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

    [Test]
    [Apartment(ApartmentState.STA)]
    public void TheDefaultRegionAndTheOnesOfTheUserAreSetInTheOptions()
    {
        (string region, string custom) = (Settings.Default.ConDefaultEC2Region, Settings.Default.CustomAwsRegions);
        string ofDefaultConnection = DefaultConnectionInfo.Instance.EC2Region;
        (Func<string> configured, Func<string> configuredCustom) = (AwsRegions.ConfiguredDefault, AwsRegions.ConfiguredCustom);
        try
        {
            ConnectorQuestions.Register();
            Settings.Default.ConDefaultEC2Region = "eu-west-1";
            Settings.Default.CustomAwsRegions = "";

            Change(page =>
            {
                Assert.That(page.cboAwsRegion.DropDownStyle, Is.EqualTo(ComboBoxStyle.DropDownList));
                Assert.That(page.cboAwsRegion.Text, Does.StartWith("eu-west-1 – "));
                Assert.That(page.cboAwsRegion.Items, Has.Count.EqualTo(AwsRegions.Known.Count));
                page.EditAwsRegions = _ => [("xx-newplace-1", "New place")];
                page.btnAwsRegions.PerformClick();
                Assert.That(page.cboAwsRegion.Text, Does.StartWith("eu-west-1 – "), "the choice stays");
                page.cboAwsRegion.SelectedItem = "xx-newplace-1 – New place";
            });
            Assert.That((AwsRegions.Default, DefaultConnectionInfo.Instance.EC2Region), Is.EqualTo(("xx-newplace-1", "xx-newplace-1")));
            Assert.That(AwsRegions.Custom, Is.EqualTo(new[] { ("xx-newplace-1", "New place") }));

            // A removed region stays the default one until another is chosen.
            Change(page =>
            {
                page.EditAwsRegions = _ => [];
                page.btnAwsRegions.PerformClick();
                Assert.That(page.cboAwsRegion.Text, Is.EqualTo(string.Format(Language.Ec2RegionOther, "xx-newplace-1")));
            });
            Assert.That(AwsRegions.Custom, Is.Empty);
            Assert.That(AwsRegions.Default, Is.EqualTo("xx-newplace-1"));
        }
        finally
        {
            (Settings.Default.ConDefaultEC2Region, Settings.Default.CustomAwsRegions) = (region, custom);
            DefaultConnectionInfo.Instance.EC2Region = ofDefaultConnection;
            (AwsRegions.ConfiguredDefault, AwsRegions.ConfiguredCustom) = (configured, configuredCustom);
            FrmMain.Default.tmrAutoSave.Enabled = false;
        }

        static void Change(Action<ConnectionsPage> change)
        {
            using ConnectionsPage page = new();
            using Form window = new();
            window.Controls.Add(page);
            window.Show(); // a button that is not shown cannot be clicked
            page.LoadSettings();
            change(page);
            page.SaveSettings();
        }
    }

    private static PropertyDescriptor RegionProperty() => new PluginConnectionPropertyDescriptor(new ConnectionPropertyDefinition
    {
        Key = LegacyPluginDataMigrator.AwsRegionKey, Category = "AWS", DisplayName = "EC2 region", UnlistedChoiceText = "{0} – other",
        Choices = [new PluginPropertyChoice("", "Default"), new PluginPropertyChoice("eu-west-1", "eu-west-1 – Europe (Ireland)")]
    });

    private static string[] Offered(TypeConverter converter, ITypeDescriptorContext context) =>
        converter.GetStandardValues(context)!.Cast<string>().Select(value => converter.ConvertToString(context, value)).ToArray();

    private static string Stored(ConnectionInfo connection) => connection.GetPluginProperty(LegacyPluginDataMigrator.AwsRegionKey);

    /// <summary>What the property grid passes to the converter.</summary>
    private sealed class Context(ConnectionInfo connection) : ITypeDescriptorContext
    {
        public IContainer Container => null;
        public object Instance => connection;
        public PropertyDescriptor PropertyDescriptor => null;
        public object GetService(Type serviceType) => null;
        public void OnComponentChanged() { }
        public bool OnComponentChanging() => true;
    }
}
