using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Connection;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Tests.Config.Connections;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

[Apartment(ApartmentState.STA)]
public class ConnectionsFileFormat30Tests
{
    private const string MasterPassword = "Synthetic-30-Master!";
    private const string UnicodePassword = "Synthetic łą päss 漢字 \U0001F600";

    private int _prompts;
    private string _directory;
    private bool _wasLoaded;
    private bool _useDpapiProtection;
    private bool _encryptCompleteFile;
    private BlockCipherEngines _engine;
    private BlockCipherModes _mode;
    private int _iterationsSetting;

    [SetUp]
    public void Setup()
    {
        _prompts = 0;
        _directory = Path.Combine(Path.GetTempPath(), "huherko-format-30-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;

        var settings = HuherkoRemote.Properties.OptionsSecurityPage.Default;
        _useDpapiProtection = settings.UseDpapiProtection;
        _encryptCompleteFile = settings.EncryptCompleteConnectionsFile;
        _engine = settings.EncryptionEngine;
        _mode = settings.EncryptionBlockCipherMode;
        _iterationsSetting = settings.EncryptionKeyDerivationIterations;
        settings.UseDpapiProtection = false;
        settings.EncryptCompleteConnectionsFile = false;
        settings.EncryptionEngine = BlockCipherEngines.AES;
        settings.EncryptionBlockCipherMode = BlockCipherModes.GCM;
    }

    [TearDown]
    public void Teardown()
    {
        var settings = HuherkoRemote.Properties.OptionsSecurityPage.Default;
        settings.UseDpapiProtection = _useDpapiProtection;
        settings.EncryptCompleteConnectionsFile = _encryptCompleteFile;
        settings.EncryptionEngine = _engine;
        settings.EncryptionBlockCipherMode = _mode;
        settings.EncryptionKeyDerivationIterations = _iterationsSetting;
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, true);
    }

    #region Writing

    [Test]
    public void RootElementSaysHowTheKeyIsDerived()
    {
        XElement root = XDocument.Parse(Serialize(SyntheticConnections.BuildModel(MasterPassword))).Root;

        Assert.Multiple(() =>
        {
            Assert.That(root.Attribute("ConfVersion")?.Value, Is.EqualTo("3.0"));
            Assert.That(root.Attribute("KdfAlgorithm")?.Value, Is.EqualTo("Pbkdf2Sha256"));
            Assert.That(root.Attribute("KdfIterations")?.Value, Is.EqualTo("600000"));
            Assert.That(Convert.FromBase64String(root.Attribute("KdfSalt")!.Value), Has.Length.EqualTo(16));
            Assert.That(root.Attribute("EncryptionEngine")?.Value, Is.EqualTo("AES"));
            Assert.That(root.Attribute("BlockCipherMode")?.Value, Is.EqualTo("GCM"));
            Assert.That(root.Attribute("FullFileEncryption")?.Value, Is.EqualTo("false"));
            Assert.That(root.Attribute("KeyProtection"), Is.Null);
        });
    }

    [Test]
    public void SavedFileHoldsNeitherPasswordsNorSecretsInPlainText()
    {
        string xml = Serialize(SyntheticConnections.BuildModel(MasterPassword));

        Assert.That(xml, Does.Not.Contain(MasterPassword));
        foreach (string secret in SyntheticConnections.Secrets)
            Assert.That(xml, Does.Not.Contain(secret));
    }

    [Test]
    public void EachSaveGetsASaltOfItsOwn()
    {
        string first = Path.Combine(_directory, "first.xml");
        string second = Path.Combine(_directory, "second.xml");
        ConnectionTreeModel model = SyntheticConnections.BuildModel(MasterPassword);

        new XmlConnectionsSaver(first, new SaveFilter()).Save(model);
        string saltOfFirst = SaltOf(File.ReadAllText(first));
        new XmlConnectionsSaver(second, new SaveFilter()).Save(model);
        string saltOfSecond = SaltOf(File.ReadAllText(second));
        new XmlConnectionsSaver(first, new SaveFilter()).Save(model);
        string saltOfFirstSavedAgain = SaltOf(File.ReadAllText(first));

        Assert.That(new[] { saltOfFirst, saltOfSecond, saltOfFirstSavedAgain }, Is.Unique);
    }

    [Test]
    public void TwoNewFilesGetDifferentSalts()
    {
        string first = Serialize(SyntheticConnections.BuildModel());
        string second = Serialize(SyntheticConnections.BuildModel());

        Assert.That(SaltOf(second), Is.Not.EqualTo(SaltOf(first)));
    }

    [Test]
    public void ChangingTheMasterPasswordChangesTheSaltAndRetiresTheOldPassword()
    {
        string path = Path.Combine(_directory, "confCons.xml");
        ConnectionTreeModel model = SyntheticConnections.BuildModel(MasterPassword);
        new XmlConnectionsSaver(path, new SaveFilter()).Save(model);
        string saltBefore = SaltOf(File.ReadAllText(path));

        model.RootNodes.OfType<RootNodeInfo>().First().PasswordString = UnicodePassword;
        new XmlConnectionsSaver(path, new SaveFilter()).Save(model);
        string saved = File.ReadAllText(path);

        Assert.That(SaltOf(saved), Is.Not.EqualTo(saltBefore));
        Assert.That(Deserializer(MasterPassword).Deserialize(saved), Is.Null);
        SyntheticConnections.AssertSameAsBuilt(Deserializer(UnicodePassword).Deserialize(saved));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SaverWritesFormat30ThatLoadsAgain(bool fullFileEncryption)
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = fullFileEncryption;
        string path = Path.Combine(_directory, "confCons.xml");

        new XmlConnectionsSaver(path, new SaveFilter()).Save(SyntheticConnections.BuildModel(MasterPassword));

        string saved = File.ReadAllText(path);
        XElement root = XDocument.Parse(saved).Root;
        Assert.That(root.Attribute("ConfVersion")?.Value, Is.EqualTo("3.0"));
        Assert.That(root.Elements().Any(), Is.EqualTo(!fullFileEncryption));
        SyntheticConnections.AssertSameAsBuilt(Deserializer(MasterPassword).Deserialize(saved));
    }

    [TestCaseSource(nameof(EngineAndModeCombinations))]
    public void SaverUsesTheEngineAndModeOfTheSettings(BlockCipherEngines engine, BlockCipherModes mode)
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionEngine = engine;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode = mode;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = true;
        string path = Path.Combine(_directory, "confCons.xml");

        new XmlConnectionsSaver(path, new SaveFilter()).Save(SyntheticConnections.BuildModel(MasterPassword));

        string saved = File.ReadAllText(path);
        XElement root = XDocument.Parse(saved).Root;
        Assert.That(root.Attribute("EncryptionEngine")?.Value, Is.EqualTo(engine.ToString()));
        Assert.That(root.Attribute("BlockCipherMode")?.Value, Is.EqualTo(mode.ToString()));
        SyntheticConnections.AssertSameAsBuilt(Deserializer(MasterPassword).Deserialize(saved));
    }

    [Test]
    public void TheIterationSettingDoesNotApplyToTheConnectionsFile()
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionKeyDerivationIterations = 12_345;

        ICryptographyProvider provider = new ConnectionsFileCryptoProviderFactory().Build();

        Assert.That(provider, Is.TypeOf<DerivedKeyCryptographyProvider>());
        Assert.That(provider.KeyDerivationIterations, Is.EqualTo(600_000));
    }

    [Test]
    public void EveryProviderForTheConnectionsFileHasANewSalt()
    {
        ConnectionsFileCryptoProviderFactory factory = new();

        byte[] first = ((DerivedKeyCryptographyProvider)factory.Build()).GetSalt();
        byte[] second = ((DerivedKeyCryptographyProvider)factory.Build()).GetSalt();

        Assert.That(second, Is.Not.EqualTo(first));
    }

    [Test]
    public void DpapiProtectedFileStaysInTheEarlierFormat()
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.UseDpapiProtection = true;
        string path = Path.Combine(_directory, "confCons.xml");

        new XmlConnectionsSaver(path, new SaveFilter()).Save(SyntheticConnections.BuildModel());

        XElement root = XDocument.Parse(File.ReadAllText(path)).Root;
        Assert.That(root.Attribute("ConfVersion")?.Value, Is.EqualTo("2.9"));
        Assert.That(root.Attribute("KeyProtection")?.Value, Is.EqualTo("Dpapi"));
        Assert.That(root.Attribute("KdfAlgorithm"), Is.Null);
        Assert.That(root.Attribute("KdfSalt"), Is.Null);
    }

    [Test]
    public void NodeSerializerFollowsTheProvider()
    {
        using DerivedKeyCryptographyProvider derived = new(DerivedKeyCryptographyProvider.NewSalt());

        Assert.That(XmlConnectionSerializerFactory.BuildNodeSerializer(derived, "key".ConvertToSecureString(), new SaveFilter()).Version,
                    Is.EqualTo(new Version(3, 0)));
        Assert.That(XmlConnectionSerializerFactory.BuildNodeSerializer(new AeadCryptographyProvider(), "key".ConvertToSecureString(), new SaveFilter()).Version,
                    Is.EqualTo(new Version(2, 9)));
    }

    /// <summary>The connections in a user profile are written like a connections file, but DPAPI is only for the file.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void ConnectionsOfAProfileAreWrittenInThisFormat(bool useDpapiForTheFile)
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.UseDpapiProtection = useDpapiForTheFile;
        string saved = null;
        IConnectionProfileDataProvider dataProvider = Substitute.For<IConnectionProfileDataProvider>();
        dataProvider.When(p => p.Save(Arg.Any<string>())).Do(call => saved = call.Arg<string>());

        new ProfileConnectionsSaver(dataProvider, new SaveFilter()).Save(SyntheticConnections.BuildModel(MasterPassword));

        XElement root = XDocument.Parse(saved).Root;
        Assert.That(root.Attribute("ConfVersion")?.Value, Is.EqualTo("3.0"));
        Assert.That(root.Attribute("KdfAlgorithm")?.Value, Is.EqualTo("Pbkdf2Sha256"));
        Assert.That(root.Attribute("KdfIterations")?.Value, Is.EqualTo("600000"));
        Assert.That(root.Attribute("KeyProtection"), Is.Null);
        SyntheticConnections.AssertSameAsBuilt(Deserializer(MasterPassword).Deserialize(saved));
    }

    #endregion

    #region Reading

    [TestCase(null, false)]
    [TestCase(null, true)]
    [TestCase(MasterPassword, false)]
    [TestCase(MasterPassword, true)]
    [TestCase(UnicodePassword, false)]
    [TestCase(UnicodePassword, true)]
    public void LoadsWhatWasSaved(string masterPassword, bool fullFileEncryption)
    {
        string xml = Serialize(SyntheticConnections.BuildModel(masterPassword), fullFileEncryption);

        ConnectionTreeModel loaded = Deserializer(masterPassword).Deserialize(xml);

        SyntheticConnections.AssertSameAsBuilt(loaded);
        Assert.That(loaded.RootNodes.OfType<RootNodeInfo>().First().PasswordString, Is.EqualTo(masterPassword ?? "mR3m"));
        Assert.That(_prompts, Is.EqualTo(masterPassword == null ? 0 : 1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void WrongPasswordLoadsNothing(bool fullFileEncryption)
    {
        string xml = Serialize(SyntheticConnections.BuildModel(MasterPassword), fullFileEncryption);
        int messagesBefore = Runtime.MessageCollector.Messages.Count();

        ConnectionTreeModel loaded = Deserializer(SyntheticConnections.WrongPassword).Deserialize(xml);

        Assert.That(loaded, Is.Null);
        Assert.That(_prompts, Is.EqualTo(3));
        AssertNoSecretsInMessages(messagesBefore, MasterPassword, SyntheticConnections.WrongPassword);
    }

    [TestCase("paššword", "password")]
    [TestCase("Synthetic-ł", "Synthetic-B")]
    public void PasswordThatOnlyLooksAlikeDoesNotOpenTheFile(string masterPassword, string similarPassword)
    {
        string xml = Serialize(SyntheticConnections.BuildModel(masterPassword));

        Assert.That(Deserializer(similarPassword).Deserialize(xml), Is.Null);
        SyntheticConnections.AssertSameAsBuilt(Deserializer(masterPassword).Deserialize(xml));
    }

    [Test]
    public void FileWithoutKdfAlgorithmStillLoads()
    {
        string xml = WithRootAttribute(Serialize(SyntheticConnections.BuildModel(MasterPassword)), "KdfAlgorithm", null);

        SyntheticConnections.AssertSameAsBuilt(Deserializer(MasterPassword).Deserialize(xml));
    }

    /// <summary>
    /// A file of format 3.0 as written before the algorithm had an attribute, put together with
    /// .NET's own primitives and without an XML declaration.
    /// </summary>
    [Test]
    public void FileWrittenWithoutThisCodeLoads()
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(UnicodePassword), salt, 600_000, HashAlgorithmName.SHA256, 32);
        XNamespace mrng = "http://mremoteng.org";
        XElement root = new(mrng + "Connections",
            new XAttribute(XNamespace.Xmlns + "mrng", mrng),
            new XAttribute("Name", "Connections"),
            new XAttribute("Export", "false"),
            new XAttribute("EncryptionEngine", "AES"),
            new XAttribute("BlockCipherMode", "GCM"),
            new XAttribute("KdfIterations", "600000"),
            new XAttribute("KdfSalt", Convert.ToBase64String(salt)),
            new XAttribute("FullFileEncryption", "false"),
            new XAttribute("Protected", Protect(key, "ThisIsProtected")),
            new XAttribute("ConfVersion", "3.0"),
            new XElement("Node",
                new XAttribute("Name", "synthetic-hand-built"),
                new XAttribute("Type", "Connection"),
                new XAttribute("Hostname", "hand-built.example.invalid"),
                new XAttribute("Password", Protect(key, "synthetic-hand-built-secret"))));

        ConnectionTreeModel loaded = Deserializer(UnicodePassword).Deserialize(root.ToString());

        ConnectionInfo connection = loaded.GetRecursiveChildList().Single();
        Assert.That(connection.Hostname, Is.EqualTo("hand-built.example.invalid"));
        Assert.That(connection.Password, Is.EqualTo("synthetic-hand-built-secret"));
    }

    private static IEnumerable<TestCaseData> InvalidRootAttributes()
    {
        (string Attribute, string Value)[] cases =
        [
            ("KdfAlgorithm", "Pbkdf2Sha1"),
            ("KdfAlgorithm", "pbkdf2sha256"),
            ("KdfAlgorithm", " Pbkdf2Sha256"),
            ("KdfAlgorithm", "Argon2id"),
            ("KdfAlgorithm", ""),
            ("KdfSalt", null),
            ("KdfSalt", ""),
            ("KdfSalt", "not base64!"),
            ("KdfSalt", Convert.ToBase64String(new byte[8])),
            ("KdfSalt", Convert.ToBase64String(new byte[15])),
            ("KdfSalt", Convert.ToBase64String(new byte[17])),
            ("KdfSalt", Convert.ToBase64String(new byte[32])),
            ("KdfSalt", new string('A', 100_000)),
            ("KdfIterations", null),
            ("KdfIterations", ""),
            ("KdfIterations", "many"),
            ("KdfIterations", "-600000"),
            ("KdfIterations", "+600000"),
            ("KdfIterations", " 600000"),
            ("KdfIterations", "600000.0"),
            ("KdfIterations", "6e5"),
            ("KdfIterations", "0"),
            ("KdfIterations", "1000"),
            ("KdfIterations", "10000"),
            ("KdfIterations", "599999"),
            ("KdfIterations", (DerivedKeyCryptographyProvider.MaximumIterations + 1).ToString()),
            ("KdfIterations", "2147483647"),
            ("KdfIterations", "2147483648"),
            ("KdfIterations", "99999999999999999999"),
            ("EncryptionEngine", null),
            ("EncryptionEngine", "0"),
            ("EncryptionEngine", "aes"),
            ("EncryptionEngine", "Rijndael"),
            ("BlockCipherMode", null),
            ("BlockCipherMode", "1"),
            ("BlockCipherMode", "CBC"),
            ("KeyProtection", "Dpapi"),
            ("KeyProtection", ""),
            ("Protected", null),
            ("Protected", ""),
            ("Protected", "AAAA"),
            ("Protected", "not base64!"),
            ("FullFileEncryption", null),
            ("FullFileEncryption", "yes"),
            ("FullFileEncryption", "true"),
            ("ConfVersion", null),
            ("ConfVersion", "2.9"),
            ("ConfVersion", "2.6"),
            ("ConfVersion", "1.0")
        ];

        // Numbered, because long values are cut and would otherwise give two cases one name.
        return cases.Select((c, index) => new TestCaseData(c.Attribute, c.Value)
            .SetArgDisplayNames(c.Attribute, $"#{index:00}", c.Value == null ? "missing" : c.Value[..Math.Min(c.Value.Length, 20)]));
    }

    [TestCaseSource(nameof(InvalidRootAttributes))]
    public void InvalidRootAttributeRefusesTheFile(string attribute, string value)
    {
        // Without the XML declaration, so an attempt to decrypt the file the way 2.5 did would show.
        string xml = WithRootAttribute(Serialize(SyntheticConnections.BuildModel(MasterPassword)), attribute, value);

        AssertRefusedBeforeAnyPassword(xml);
    }

    [Test]
    public void Format30FileWithoutEitherKdfAttributeIsRefused()
    {
        string xml = Serialize(SyntheticConnections.BuildModel(MasterPassword));
        xml = WithRootAttribute(WithRootAttribute(xml, "KdfAlgorithm", null), "KdfSalt", null);

        AssertRefusedBeforeAnyPassword(xml);
    }

    [Test]
    public void FullyEncryptedFileThatSaysItIsNotIsRefused()
    {
        string xml = WithRootAttribute(Serialize(SyntheticConnections.BuildModel(MasterPassword), fullFileEncryption: true),
                                       "FullFileEncryption", "false");

        AssertRefusedBeforeAnyPassword(xml);
    }

    [Test]
    public void FileWithoutAnXmlDeclarationLoads()
    {
        string xml = XDocument.Parse(Serialize(SyntheticConnections.BuildModel(MasterPassword))).ToString();
        Assert.That(xml, Does.Not.StartWith("<?xml"));

        SyntheticConnections.AssertSameAsBuilt(Deserializer(MasterPassword).Deserialize(xml));
        Assert.That(_prompts, Is.EqualTo(1));
    }

    [Test]
    public void ChangedProtectedValueLoadsNothing()
    {
        string xml = Serialize(SyntheticConnections.BuildModel(MasterPassword));
        string changed = Flip(XDocument.Parse(xml).Root.Attribute("Protected")!.Value, FlipTarget.Tag);

        Assert.That(Deserializer(MasterPassword).Deserialize(WithRootAttribute(xml, "Protected", changed)), Is.Null);
    }

    [Test]
    public void ChangedSaltLoadsNothing()
    {
        string xml = Serialize(SyntheticConnections.BuildModel(MasterPassword));
        string otherSalt = Convert.ToBase64String(DerivedKeyCryptographyProvider.NewSalt());

        Assert.That(Deserializer(MasterPassword).Deserialize(WithRootAttribute(xml, "KdfSalt", otherSalt)), Is.Null);
    }

    private static IEnumerable<TestCaseData> EncryptedNodeValues()
    {
        string[] nodes = [SyntheticConnections.FirstName, SyntheticConnections.FolderName, SyntheticConnections.NestedName];
        string[] attributes = ["Password", "VNCProxyPassword", "RDGatewayPassword", "RDGatewayAccessToken"];
        return from node in nodes
               from attribute in attributes
               select new TestCaseData(node, attribute);
    }

    [TestCaseSource(nameof(EncryptedNodeValues))]
    public void OneValueThatCannotBeDecryptedRefusesTheWholeFile(string node, string attribute)
    {
        string xml = WithNodeAttribute(Serialize(SyntheticConnections.BuildModel(MasterPassword)), node, attribute,
                                       value => Flip(value, FlipTarget.Tag));

        AssertWholeLoadFails(xml);
    }

    [TestCase(FlipTarget.Nonce)]
    [TestCase(FlipTarget.CipherText)]
    [TestCase(FlipTarget.Tag)]
    [TestCase(FlipTarget.Truncated)]
    [TestCase(FlipTarget.NotBase64)]
    public void DamagedValueRefusesTheWholeFile(FlipTarget damage)
    {
        string xml = WithNodeAttribute(Serialize(SyntheticConnections.BuildModel(MasterPassword)),
                                       SyntheticConnections.NestedName, "Password", value => Flip(value, damage));

        AssertWholeLoadFails(xml);
    }

    [TestCase(FlipTarget.Nonce)]
    [TestCase(FlipTarget.CipherText)]
    [TestCase(FlipTarget.Tag)]
    [TestCase(FlipTarget.Truncated)]
    [TestCase(FlipTarget.NotBase64)]
    public void DamagedFullyEncryptedContentRefusesTheWholeFile(FlipTarget damage)
    {
        XDocument document = XDocument.Parse(Serialize(SyntheticConnections.BuildModel(MasterPassword), fullFileEncryption: true));
        document.Root!.Value = Flip(document.Root.Value, damage);

        AssertWholeLoadFails(document.Declaration + Environment.NewLine + document);
    }

    [Test]
    public void FailedImportLeavesTheLoadedFileAsItWas()
    {
        string xml = WithNodeAttribute(Serialize(SyntheticConnections.BuildModel(MasterPassword)),
                                       SyntheticConnections.FirstName, "Password", value => Flip(value, FlipTarget.Tag));
        Runtime.ConnectionsService.IsConnectionsFileLoaded = true;

        Assert.That(() => Deserializer(MasterPassword).Deserialize(xml, import: true),
                    Throws.TypeOf<HuherkoRemote.Security.EncryptionException>());
        Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.True);
    }

    /// <summary>
    /// A connection that is loaded without its damaged value, and without every setting after it,
    /// would be written back like that by the next save.
    /// </summary>
    [Test]
    public void EarlierFormatWithADamagedValueDoesNotLoadInPart()
    {
        ConnectionTreeModel model = SyntheticConnections.BuildModel(MasterPassword);
        string xml = new XmlConnectionSerializerFactory().Build(new AeadCryptographyProvider(), model)
            .Serialize(model.RootNodes.OfType<RootNodeInfo>().First());
        xml = WithNodeAttribute(xml, SyntheticConnections.NestedName, "Password", value => Flip(value, FlipTarget.Tag), keepDeclaration: true);

        AssertWholeLoadFails(xml);
    }

    [TestCase(0.2, true)]
    [TestCase(2.6, true)]
    [TestCase(2.9, true)]
    [TestCase(3.0, true)]
    [TestCase(2.95, false)]
    [TestCase(3.1, false)]
    [TestCase(4.0, false)]
    [TestCase(double.NaN, false)]
    [TestCase(double.PositiveInfinity, false)]
    public void OnlyKnownVersionsAreSupported(double version, bool supported)
    {
        Assert.That(XmlConnectionsFileFormat30.IsSupportedVersion(version), Is.EqualTo(supported));
    }

    #endregion

    #region Helpers

    public enum FlipTarget
    {
        Nonce,
        CipherText,
        Tag,
        Truncated,
        NotBase64
    }

    private static IEnumerable<TestCaseData> EngineAndModeCombinations()
    {
        foreach (BlockCipherEngines engine in Enum.GetValues<BlockCipherEngines>())
        foreach (BlockCipherModes mode in Enum.GetValues<BlockCipherModes>())
            yield return new TestCaseData(engine, mode);
    }

    private XmlConnectionsDeserializer Deserializer(string password) =>
        new(() =>
        {
            _prompts++;
            return (password ?? "mR3m").ConvertToSecureString();
        });

    private static string Serialize(ConnectionTreeModel model, bool fullFileEncryption = false)
    {
        using DerivedKeyCryptographyProvider provider = new(DerivedKeyCryptographyProvider.NewSalt());
        return new XmlConnectionSerializerFactory()
            .Build(provider, model, useFullEncryption: fullFileEncryption)
            .Serialize(model.RootNodes.OfType<RootNodeInfo>().First());
    }

    private static string SaltOf(string xml) => XDocument.Parse(xml).Root!.Attribute("KdfSalt")!.Value;

    // The result has no XML declaration. A null value removes the attribute.
    private static string WithRootAttribute(string xml, string attribute, string value)
    {
        XDocument document = XDocument.Parse(xml);
        document.Root!.SetAttributeValue(attribute, value);
        return document.ToString();
    }

    private static string WithNodeAttribute(string xml, string node, string attribute, Func<string, string> change,
                                            bool keepDeclaration = false)
    {
        XDocument document = XDocument.Parse(xml);
        XElement element = document.Descendants("Node").Single(n => n.Attribute("Name")?.Value == node);
        string value = element.Attribute(attribute)!.Value;
        Assert.That(value, Is.Not.Empty, "There is nothing to damage.");
        element.SetAttributeValue(attribute, change(value));
        return keepDeclaration ? document.Declaration + Environment.NewLine + document : document.ToString();
    }

    private static string Flip(string value, FlipTarget target)
    {
        if (target == FlipTarget.NotBase64)
            return "!" + value.Substring(1);

        byte[] bytes = Convert.FromBase64String(value);
        if (target == FlipTarget.Truncated)
            return Convert.ToBase64String(bytes, 0, 20);

        int index = target switch
        {
            FlipTarget.Nonce => 0,
            FlipTarget.CipherText => 12,
            _ => bytes.Length - 1
        };
        bytes[index] ^= 0x01;
        return Convert.ToBase64String(bytes);
    }

    private static string Protect(byte[] key, string text)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] plainText = Encoding.UTF8.GetBytes(text);
        byte[] cipherText = new byte[plainText.Length];
        byte[] tag = new byte[16];
        using AesGcm aes = new(key, 16);
        aes.Encrypt(nonce, plainText, cipherText, tag);
        return Convert.ToBase64String(nonce.Concat(cipherText).Concat(tag).ToArray());
    }

    private void AssertRefusedBeforeAnyPassword(string xml)
    {
        int messagesBefore = Runtime.MessageCollector.Messages.Count();

        Assert.That(() => Deserializer(MasterPassword).Deserialize(xml), Throws.TypeOf<ConnectionFileFormatException>());

        Assert.That(_prompts, Is.Zero, "No password may be asked for.");
        AssertNoSecretsInMessages(messagesBefore, MasterPassword);
    }

    private void AssertWholeLoadFails(string xml)
    {
        Runtime.ConnectionsService.IsConnectionsFileLoaded = true;
        int messagesBefore = Runtime.MessageCollector.Messages.Count();
        ConnectionTreeModel loaded = null;

        HuherkoRemote.Security.EncryptionException exception = Assert.Throws<HuherkoRemote.Security.EncryptionException>(
            () => loaded = Deserializer(MasterPassword).Deserialize(xml));

        Assert.That(loaded, Is.Null);
        Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.False);
        foreach (string secret in SyntheticConnections.Secrets.Append(MasterPassword))
            Assert.That(exception.ToString(), Does.Not.Contain(secret));
        AssertNoSecretsInMessages(messagesBefore, MasterPassword);
    }

    private static void AssertNoSecretsInMessages(int messagesBefore, params string[] passwords)
    {
        string messages = string.Join(Environment.NewLine,
                                      Runtime.MessageCollector.Messages.Skip(messagesBefore).Select(m => m.Text));
        foreach (string secret in SyntheticConnections.Secrets.Concat(passwords))
            Assert.That(messages, Does.Not.Contain(secret));
    }

    #endregion
}
