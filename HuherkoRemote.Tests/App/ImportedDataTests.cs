using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.Config.Connections;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>
/// Reads what the installed program copied from an installed mRemoteNG. Tools/Test-Installer.ps1 prepares the data and
/// sets the environment variable; without it these tests are ignored.
/// </summary>
[SupportedOSPlatform("windows")]
public class ImportedDataTests
{
    [SetUp]
    public void Setup()
    {
        if (Environment.GetEnvironmentVariable("HUHERKO_TEST_IMPORTED_DATA") != "1")
            Assert.Ignore("Only for Tools/Test-Installer.ps1.");
    }

    [Test]
    public void ThePasswordsOfTheConnectionsDecrypt()
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Huherko Remote", "confCons.xml");

        string password = Environment.GetEnvironmentVariable("HUHERKO_TEST_MASTER_PASSWORD");

        Assert.That(new XmlConnectionsDeserializer().Deserialize(File.ReadAllText(file)), Is.Null, "The file has no master password.");
        SyntheticConnections.AssertSameAsBuilt(new XmlConnectionsDeserializer(() => password.ConvertToSecureString()).Deserialize(File.ReadAllText(file)));
    }

    [Test]
    public void ThePasswordInTheOptionsDecrypts()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Huherko");
        string file = Directory.GetDirectories(folder, "HuherkoRemote_*")
            .SelectMany(Directory.GetDirectories)
            .OrderByDescending(version => Version.Parse(Path.GetFileName(version)))
            .Select(version => Path.Combine(version, "user.config"))
            .First();

        string stored = XDocument.Load(file).Descendants("setting").Single(setting => (string)setting.Attribute("name") == "SQLPass").Value;

        Assert.That(OptionPasswords.Unprotect(stored), Is.EqualTo("stored by the original"));
    }
}
