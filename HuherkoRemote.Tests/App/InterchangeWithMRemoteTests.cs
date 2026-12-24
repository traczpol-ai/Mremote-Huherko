using System;
using System.Linq;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Plugins;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Window;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>
/// Names that belong to the file and database formats, not to the program. With other ones, files, databases and stored
/// passwords could no longer be exchanged with mRemoteNG. OptionPasswords and the plugins have tests of their own.
/// </summary>
public class InterchangeWithMRemoteTests
{
    [Test]
    public void TheConnectionsFileHasTheNamespaceOfMRemoteNG()
    {
        var root = new XmlRootNodeSerializer().SerializeRootNodeInfo(
            new RootNodeInfo(RootNodeType.Connection), new AeadCryptographyProvider(), new Version(2, 9));

        Assert.That(root.Name.NamespaceName, Is.EqualTo("http://mremoteng.org"));
        Assert.That(root.Attributes().Single(a => a.IsNamespaceDeclaration).Name.LocalName, Is.EqualTo("mrng"));
    }

    [Test]
    public void TheDefaultEncryptionKeyIsTheSame() =>
        Assert.That(new RootNodeInfo(RootNodeType.Connection).DefaultPassword, Is.EqualTo("mR3m"));

    [Test]
    public void NewConnectionsHaveAnIconThatMRemoteNGHasToo() =>
        Assert.That(HuherkoRemote.Properties.Settings.Default.Properties["ConDefaultIcon"]!.DefaultValue, Is.EqualTo("mRemoteNG"));

    [Test]
    public void DataOfPluginsInConnectionsFilesHasTheSameKeys() =>
        Assert.That(LegacyPluginDataMigrator.AwsEnabledKey, Is.EqualTo("mRp.AWS.Enabled"));

    [TestCase("mRemote.UI.Window.ConfigWindow")]
    [TestCase("mRemoteNG.UI.Window.ConfigWindow")]
    [TestCase("HuherkoRemote.UI.Window.ConfigWindow")]
    public void ALayoutOfAnEarlierProgramIsUnderstood(string persistString) =>
        Assert.That(DockPanelLayoutLoader.ToCurrentTypeName(persistString), Is.EqualTo(typeof(ConfigWindow).ToString()));
}
