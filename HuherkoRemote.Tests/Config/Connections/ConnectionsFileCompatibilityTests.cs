using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>
/// Files in the formats up to 2.9 keep loading, are not touched by being read, and are saved in
/// format 3.0 only after a copy of them has been kept.
/// </summary>
[Apartment(ApartmentState.STA)]
public class ConnectionsFileCompatibilityTests
{
    private const string SyntheticPassword25 = "Synthetic-25-Master!";

    private string _directory;
    private string _filePath;
    private bool _wasLoaded;
    private bool _useDpapiProtection;
    private bool _encryptCompleteFile;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "huherko-compatibility-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "confCons.xml");
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        var settings = HuherkoRemote.Properties.OptionsSecurityPage.Default;
        _useDpapiProtection = settings.UseDpapiProtection;
        _encryptCompleteFile = settings.EncryptCompleteConnectionsFile;
        settings.UseDpapiProtection = false;
        settings.EncryptCompleteConnectionsFile = false;
    }

    [TearDown]
    public void Teardown()
    {
        var settings = HuherkoRemote.Properties.OptionsSecurityPage.Default;
        settings.UseDpapiProtection = _useDpapiProtection;
        settings.EncryptCompleteConnectionsFile = _encryptCompleteFile;
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, true);
    }

    #region Formats 2.5 and 2.6

    // Resource name, master password, the format in the name of the copy.
    private static IEnumerable<TestCaseData> EarlierFiles() =>
    [
        new("confCons_v2_5", "mR3m", "2.5"),
        new("confCons_v2_5_fullencryption", "mR3m", "legacy"),
        new("confCons_v2_5_passwordis_Password_fullencryption", "Password", "legacy"),
        new("confCons_v2_6", "mR3m", "2.6"),
        new("confCons_v2_6_5k_iterations", "mR3m", "2.6"),
        new("confCons_v2_6_fullencryption", "mR3m", "2.6"),
        new("confCons_v2_6_passwordis_Password", "Password", "2.6"),
        new("confCons_v2_6_passwordis_Password_fullencryption", "Password", "2.6")
    ];

    [TestCaseSource(nameof(EarlierFiles))]
    public void EarlierFileLoadsAndIsNotChangedByBeingRead(string resource, string password, string format)
    {
        byte[] original = Write(Resource(resource));

        ConnectionTreeModel loaded = Load(password);

        Assert.That(loaded, Is.Not.Null);
        Assert.That(loaded.RootNodes[0].Children, Has.Count.EqualTo(3));
        AssertOnlyTheOriginalIsThere(original);
    }

    [TestCaseSource(nameof(EarlierFiles))]
    public void FirstSaveKeepsTheFileAsItWasAndWritesFormat30(string resource, string password, string format)
    {
        byte[] original = Write(Resource(resource));
        ConnectionTreeModel loaded = Load(password);
        List<string> before = Describe(loaded);

        new XmlConnectionsSaver(_filePath, new SaveFilter()).Save(loaded);

        Assert.That(File.ReadAllBytes($"{_filePath}.v{format}.bak"), Is.EqualTo(original));
        Assert.That(VersionOfTheFile(), Is.EqualTo("3.0"));
        Assert.That(Describe(Load(password)), Is.EqualTo(before));
    }

    [TestCase("confCons_v2_5_passwordis_Password_fullencryption")]
    [TestCase("confCons_v2_6_passwordis_Password")]
    [TestCase("confCons_v2_6_passwordis_Password_fullencryption")]
    public void EarlierFileDoesNotLoadWithAWrongPassword(string resource)
    {
        byte[] original = Write(Resource(resource));

        Assert.That(LoadOrNull(SyntheticConnections.WrongPassword), Is.Null);
        AssertOnlyTheOriginalIsThere(original);
    }

    [Test]
    public void SyntheticFileOfFormat25LoadsWithItsPasswordOnly()
    {
        byte[] original = Write(SyntheticFile25());

        Assert.That(LoadOrNull(SyntheticConnections.WrongPassword), Is.Null);
        ConnectionTreeModel loaded = Load(SyntheticPassword25);

        Assert.That(loaded.GetRecursiveChildList().Single().Password, Is.EqualTo("synthetic-25-secret"));
        AssertOnlyTheOriginalIsThere(original);
    }

    #endregion

    #region Format 2.9, as saved by the version before format 3.0

    private static IEnumerable<TestCaseData> Files29() =>
        SyntheticConnections.Fixtures29.Select(f => new TestCaseData(f.FileName, f.MasterPassword, f.FullFileEncryption));

    [TestCaseSource(nameof(Files29))]
    public void FileOfFormat29LoadsAndIsNotChangedByBeingRead(string fileName, string masterPassword, bool fullFileEncryption)
    {
        byte[] original = Write(Fixture29(fileName));
        XElement root = XDocument.Load(_filePath).Root;
        Assert.That(root!.Attribute("ConfVersion")?.Value, Is.EqualTo("2.9"));
        Assert.That(root.Attribute("KdfSalt"), Is.Null);
        Assert.That(root.Attribute("FullFileEncryption")?.Value, Is.EqualTo(fullFileEncryption ? "true" : "false"));

        ConnectionTreeModel loaded = Load(masterPassword ?? "mR3m");

        SyntheticConnections.AssertSameAsBuilt(loaded);
        AssertOnlyTheOriginalIsThere(original);
    }

    [TestCaseSource(nameof(Files29))]
    public void FileOfFormat29IsCopiedAndSavedInFormat30(string fileName, string masterPassword, bool fullFileEncryption)
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = fullFileEncryption;
        byte[] original = Write(Fixture29(fileName));
        ConnectionTreeModel loaded = Load(masterPassword ?? "mR3m");

        new XmlConnectionsSaver(_filePath, new SaveFilter()).Save(loaded);

        Assert.That(File.ReadAllBytes(_filePath + ".v2.9.bak"), Is.EqualTo(original));
        Assert.That(VersionOfTheFile(), Is.EqualTo("3.0"));
        SyntheticConnections.AssertSameAsBuilt(Load(masterPassword ?? "mR3m"));
    }

    [TestCase("confCons_v2_9_password.xml")]
    [TestCase("confCons_v2_9_password_fullencryption.xml")]
    [TestCase("confCons_v2_9_latin1password.xml")]
    public void FileOfFormat29DoesNotLoadWithAWrongPassword(string fileName)
    {
        byte[] original = Write(Fixture29(fileName));

        Assert.That(LoadOrNull(SyntheticConnections.WrongPassword), Is.Null);
        AssertOnlyTheOriginalIsThere(original);
    }

    #endregion

    #region Helpers

    private static string Resource(string name) =>
        HuherkoRemote.Tests.Properties.Resources.ResourceManager.GetString(name, HuherkoRemote.Tests.Properties.Resources.Culture)
        ?? throw new InvalidOperationException($"There is no resource named {name}.");

    // Missing files fail the test: a compatibility check that quietly does not run proves nothing.
    private static byte[] Fixture29(string fileName)
    {
        string path = Path.Combine(SyntheticConnections.Fixtures29Directory(), fileName);
        Assert.That(File.Exists(path), Is.True,
                    $"{path} is missing. It has to be saved by the version without format 3.0; see artifacts/pr02.");
        return File.ReadAllBytes(path);
    }

    private static string SyntheticFile25()
    {
        LegacyRijndaelCryptographyProvider provider = new();
        var key = SyntheticPassword25.ConvertToSecureString();
        // The old cipher has no authentication, so now and then a wrong key decrypts to nonsense
        // without an error. The value is made again until the passwords used here do not.
        string marker;
        do marker = provider.Encrypt("ThisIsProtected", key);
        while (Decrypts(provider, marker, "mR3m") || Decrypts(provider, marker, SyntheticConnections.WrongPassword));

        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
               $"<Connections Name=\"Connections\" Export=\"False\" Protected=\"{marker}\" ConfVersion=\"2.5\">\r\n" +
               "  <Node Name=\"synthetic-25\" Type=\"Connection\" Hostname=\"synthetic-25.example.invalid\" " +
               $"Password=\"{provider.Encrypt("synthetic-25-secret", key)}\" Protocol=\"RDP\" Port=\"3389\" />\r\n" +
               "</Connections>";
    }

    private static bool Decrypts(ICryptographyProvider provider, string value, string password)
    {
        try
        {
            provider.Decrypt(value, password.ConvertToSecureString());
            return true;
        }
        catch (HuherkoRemote.Security.EncryptionException)
        {
            return false;
        }
    }

    private byte[] Write(string content)
    {
        File.WriteAllText(_filePath, content);
        return File.ReadAllBytes(_filePath);
    }

    private byte[] Write(byte[] content)
    {
        File.WriteAllBytes(_filePath, content);
        return content;
    }

    // Read the way XmlConnectionsLoader does, with the password given here instead of asked for.
    private ConnectionTreeModel Load(string password) =>
        new XmlConnectionsDeserializer(() => password.ConvertToSecureString())
            .Deserialize(new FileDataProvider(_filePath).Load());

    // Some earlier formats answer a wrong password with null, others with an exception.
    private ConnectionTreeModel LoadOrNull(string password)
    {
        try
        {
            return Load(password);
        }
        catch (Exception ex)
        {
            TestContext.Out.WriteLine($"The load ended with {ex.GetType().Name}.");
            return null;
        }
    }

    private void AssertOnlyTheOriginalIsThere(byte[] original)
    {
        Assert.That(File.ReadAllBytes(_filePath), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _filePath }));
    }

    private string VersionOfTheFile() => XDocument.Load(_filePath).Root!.Attribute("ConfVersion")?.Value;

    private static List<string> Describe(ConnectionTreeModel model) =>
        model.GetRecursiveChildList()
            .Select(c => string.Join("|", c.GetType().Name, c.Name, c.Parent?.Name, c.Hostname, c.Port, c.Protocol,
                                     c.Username, c.Domain, c.Password))
            .ToList();

    #endregion
}
