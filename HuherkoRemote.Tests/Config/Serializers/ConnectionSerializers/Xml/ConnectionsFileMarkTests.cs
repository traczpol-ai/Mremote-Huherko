using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HuherkoRemote.Config;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

/// <summary>A connections file that was changed without its master password is recognized, and its logins are not used without a question.</summary>
[NonParallelizable]
public class ConnectionsFileMarkTests
{
    private const string Password = "Główne hasło";

    private SettingsSnapshot _settings;
    private Func<string, bool> _askForList;
    private Func<string, bool> _askForImport;
    private Func<string, ConnectionListTrust.Answer> _askForConnection;
    private string _folder;
    private string _file;

    [SetUp]
    public void SetUp()
    {
        _settings = new SettingsSnapshot();
        (_askForList, _askForImport, _askForConnection) = (ConnectionListTrust.AskForList, ConnectionListTrust.AskForImport, ConnectionListTrust.AskForConnection);
        ConnectionListTrust.ForgetAnswers();
        OptionsSecurityPage.Default.UseDpapiProtection = false;
        OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = false;
        _folder = Directory.CreateTempSubdirectory("huherko-mark-").FullName;
        _file = Path.Combine(_folder, "confCons.xml");
    }

    [TearDown]
    public void TearDown()
    {
        (ConnectionListTrust.AskForList, ConnectionListTrust.AskForImport, ConnectionListTrust.AskForConnection) = (_askForList, _askForImport, _askForConnection);
        _settings.Dispose();
        Directory.Delete(_folder, true);
    }

    [Test]
    public void ASavedFileIsUnchanged([Values] bool isFullyEncrypted)
    {
        ConnectionInfo strange = ConnectionInfoSamples.WithEveryProperty("ą\"<&>'");
        strange.Description = "one\r\ntwo\nthree\tfour  ";
        strange.SetPluginProperty("Sample.Text", "a\r\nb\n c ");
        ConnectionTreeModel model = Model(strange, ConnectionInfoSamples.WithEveryInheritance());

        ConnectionTreeModel loaded = Read(Write(model, isFullyEncrypted));

        Assert.That(ContentOf(loaded), Is.EqualTo(ConnectionListContent.Unchanged));
        // and after it was loaded and saved again
        Assert.That(ContentOf(Read(Write(loaded, isFullyEncrypted))), Is.EqualTo(ConnectionListContent.Unchanged));
    }

    private static IEnumerable<TestCaseData> Changes()
    {
        yield return Change("host", root => Node(root, "srv").SetAttributeValue("Hostname", "other.example"));
        yield return Change("port", root => Node(root, "srv").SetAttributeValue("Port", "2222"));
        yield return Change("host of the folder", root => Node(root, "folder").SetAttributeValue("Hostname", "other.example"));
        yield return Change("inheritance added", root => Node(root, "srv").SetAttributeValue("InheritHostname", "true"));
        yield return Change("inheritance removed", root => Node(root, "inheriting").SetAttributeValue("InheritPassword", null));
        yield return Change("source of the login", root => Node(root, "srv").SetAttributeValue("ExternalCredentialProvider", "DelineaSecretServer"));
        yield return Change("options of PuTTY", root => Node(root, "srv").SetAttributeValue("SSHOptions", "-v"));
        yield return Change("tunnel", root => Node(root, "srv").SetAttributeValue("SSHTunnelConnectionName", "other"));
        yield return Change("tool before", root => Node(root, "srv").SetAttributeValue("PreExtApp", "tool"));
        yield return Change("tool after", root => Node(root, "srv").SetAttributeValue("PostExtApp", "tool"));
        yield return Change("check of the server", root => Node(root, "srv").SetAttributeValue("RDPAuthenticationLevel", null));
        yield return Change("connection added", root => root.Add(new XElement(Node(root, "srv"))));
        yield return Change("connection removed", root => Node(root, "other").Remove());
        yield return Change("connection moved", root => { XElement node = Node(root, "other"); node.Remove(); Node(root, "folder").Add(node); });
        yield return Change("passwords swapped", root =>
        {
            XAttribute one = Node(root, "srv").Attribute("Password"), two = Node(root, "other").Attribute("Password");
            (one.Value, two.Value) = (two.Value, one.Value);
        });
        yield return Change("name of the list", root => root.SetAttributeValue("Name", "other"));

        static TestCaseData Change(string name, Action<XElement> change) => new TestCaseData(change).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(Changes))]
    public void AChangeWithoutTheMasterPasswordIsRecognized(Action<XElement> change)
    {
        XDocument document = XDocument.Parse(Write(Sample()));
        change(document.Root);

        ConnectionTreeModel loaded = Read(document.ToString());

        Assert.That(ContentOf(loaded), Is.EqualTo(ConnectionListContent.Changed));
        Assert.That(loaded.GetRecursiveChildList(), Is.Not.Empty, "the list can still be opened");
    }

    [Test]
    public void AnotherFormOfTheSameContentIsNoChange()
    {
        XDocument document = XDocument.Parse(Write(Sample()));
        foreach (XElement element in document.Descendants().ToList())
            element.ReplaceAttributes(element.Attributes().Where(a => !a.IsNamespaceDeclaration).Reverse().Concat(element.Attributes().Where(a => a.IsNamespaceDeclaration)).ToArray());

        Assert.That(ContentOf(Read(document.ToString(SaveOptions.DisableFormatting))), Is.EqualTo(ConnectionListContent.Unchanged));
    }

    // By an earlier version, which does not know the mark
    [Test]
    public void AFileWithoutAMarkIsOpenedAndGetsOneWhenItIsSaved()
    {
        ConnectionTreeModel loaded = Read(WithoutMark(Write(Sample())));

        Assert.That(ContentOf(loaded), Is.EqualTo(ConnectionListContent.NotMarked));
        Assert.That(ContentOf(Read(Write(loaded))), Is.EqualTo(ConnectionListContent.Unchanged));
    }

    // Which the earlier version has checked with the password only
    [Test]
    public void TheValueStillBeginsWithTheEarlierText()
    {
        XElement root = XDocument.Parse(Write(Sample())).Root;

        Assert.That(ProviderOf(root).Decrypt(root.Attribute("Protected").Value, Password.ConvertToSecureString()), Does.StartWith("ThisIsProtected|sha256:"));
    }

    [Test]
    public void AFileProtectedByWindowsHasAMarkToo()
    {
        ConnectionTreeModel model = Sample();
        MasterRoot(model).PasswordString = "";
        string xml = new XmlConnectionSerializerFactory().Build(new DpapiCryptographyProvider(), model).Serialize(MasterRoot(model));

        Assert.That(ContentOf(new XmlConnectionsDeserializer().Deserialize(xml, true)), Is.EqualTo(ConnectionListContent.Unchanged));
        string changed = xml.Replace("srv.example", "other.example");
        Assert.That(ContentOf(new XmlConnectionsDeserializer().Deserialize(changed, true)), Is.EqualTo(ConnectionListContent.Changed));
    }

    // Otherwise a save, also an automatic one, would make the changed file look like one that the user has saved.
    [Test]
    public void AChangedFileStaysOneUntilTheUserTrustsIt()
    {
        WriteChangedFile();
        ConnectionListTrust.AskForList = _ => false;
        ConnectionTreeModel loaded = Load();
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(loaded);
        loaded = Load();
        Assert.That(ContentOf(loaded), Is.EqualTo(ConnectionListContent.Changed));

        int asked = 0;
        ConnectionListTrust.AskForList = name => { asked++; return name == "confCons.xml"; };
        loaded = Load();
        Assert.That(ContentOf(loaded), Is.Not.EqualTo(ConnectionListContent.Changed));
        Assert.That(ContentOf(Load()), Is.EqualTo(ConnectionListContent.Unchanged));
        Assert.That(asked, Is.EqualTo(1), "a file that is trusted is not asked about again");
        Assert.That(loaded.GetRecursiveChildList().Single(c => c.Name == "srv").Password, Is.EqualTo("secret"));
    }

    // The passwords in an earlier copy can still be decrypted, so it must not pass for a file that never had a mark.
    [Test]
    public void AnEarlierCopyInPlaceOfAMarkedFileIsAskedAbout()
    {
        string earlier = WithoutMark(Write(Sample()));
        File.WriteAllText(_file, earlier);
        Assert.That(ContentOf(Load()), Is.EqualTo(ConnectionListContent.NotMarked));

        new XmlConnectionsSaver(_file, new SaveFilter()).Save(Sample());
        File.WriteAllText(_file, earlier);
        bool asked = false;
        ConnectionListTrust.AskForList = _ => { asked = true; return false; };

        Assert.That(ContentOf(Load()), Is.EqualTo(ConnectionListContent.Changed));
        Assert.That(asked, Is.True);
    }

    [Test]
    public void EachConnectionOfAChangedFileIsAskedAboutOnce()
    {
        ConnectionInfo server = ChangedList().GetRecursiveChildList().Single(c => c.Name == "srv");
        List<string> questions = [];
        ConnectionListTrust.AskForConnection = text => { questions.Add(text); return ConnectionListTrust.Answer.Once; };

        Assert.That(ConnectionListTrust.Allow(server), Is.True);
        Assert.That(ConnectionListTrust.Allow(server), Is.True);
        Assert.That(questions.Single(), Does.Contain("srv.example").And.Contain("-v").And.Contain("user").And.Not.Contain("secret"));

        server.Hostname = "another.example";
        Assert.That(ConnectionListTrust.Allow(server), Is.True);
        Assert.That(questions, Has.Count.EqualTo(2), "another server needs another answer");

        ConnectionListTrust.AskForConnection = _ => ConnectionListTrust.Answer.Refuse;
        Assert.That(ConnectionListTrust.Allow(server), Is.True, "allowed already");
        server.PreExtApp = "tool";
        Assert.That(ConnectionListTrust.Allow(server), Is.False);

        ConnectionListTrust.AskForConnection = _ => ConnectionListTrust.Answer.TrustList;
        Assert.That(ConnectionListTrust.Allow(server), Is.True);
        ConnectionListTrust.AskForConnection = _ => throw new InvalidOperationException();
        server.Hostname = "yet another.example";
        Assert.That(ConnectionListTrust.Allow(server), Is.True);
    }

    [Test]
    public void OtherConnectionsAreNotAskedAbout()
    {
        ConnectionListTrust.AskForConnection = _ => throw new InvalidOperationException();

        Assert.That(ConnectionListTrust.Allow(null), Is.True);
        Assert.That(ConnectionListTrust.Allow(new ConnectionInfo { IsQuickConnect = true }), Is.True);
        Assert.That(ConnectionListTrust.Allow(Sample().GetRecursiveChildList().First()), Is.True);
    }

    [Test]
    public void ARefusedConnectionIsNeitherOpenedNorPassedToATool()
    {
        ConnectionInfo server = ChangedList().GetRecursiveChildList().Single(c => c.Name == "srv");
        int asked = 0;
        ConnectionListTrust.AskForConnection = _ => { asked++; return ConnectionListTrust.Answer.Refuse; };
        string proof = Path.Combine(_folder, "started.txt");

        new ConnectionInitiator().OpenConnection(server);
        Assert.That(() => asked, Is.EqualTo(1).After(5000, 50));
        new ExternalTool("tool", "cmd.exe", $"/c echo x> \"{proof}\"") { WaitForExit = true }.Start(server);

        Assert.That(asked, Is.EqualTo(2));
        Assert.That(server.OpenConnections, Is.Empty);
        Assert.That(File.Exists(proof), Is.False);
    }

    [Test]
    public void AChangedFileIsOnlyImportedIfTheUserWantsIt([Values] bool accepts)
    {
        WriteChangedFile();
        ConnectionListTrust.AskForImport = _ => accepts;
        ContainerInfo destination = new();

        new NativeXmlImporter(() => Password.ConvertToSecureString()).Import(_file, destination);

        Assert.That(destination.Children, Has.Count.EqualTo(accepts ? 1 : 0));
    }

    private static ConnectionTreeModel Sample()
    {
        ContainerInfo folder = new() { Name = "folder", Password = "of the folder" };
        ConnectionInfo server = Connection("srv", "secret");
        server.Protocol = ProtocolType.SSH2;
        server.Username = "user";
        server.SSHOptions = "-C";
        folder.AddChild(server);
        ConnectionInfo inheriting = Connection("inheriting", "");
        inheriting.Inheritance.Password = true;
        folder.AddChild(inheriting);
        return Model(folder, Connection("other", "another secret"));
    }

    private static ConnectionInfo Connection(string name, string password)
    {
        ConnectionInfo connection = new() { Name = name, Hostname = $"{name}.example", Password = password };
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }

    private static ConnectionTreeModel Model(params ConnectionInfo[] children)
    {
        RootNodeInfo root = new(RootNodeType.Connection) { PasswordString = Password };
        foreach (ConnectionInfo child in children) root.AddChild(child);
        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        return model;
    }

    private static string Write(ConnectionTreeModel model, bool isFullyEncrypted = false)
    {
        using DerivedKeyCryptographyProvider provider = new(DerivedKeyCryptographyProvider.NewSalt());
        return new XmlConnectionSerializerFactory().Build(provider, model, null, isFullyEncrypted).Serialize(MasterRoot(model));
    }

    private static ConnectionTreeModel Read(string xml) =>
        new XmlConnectionsDeserializer(() => Password.ConvertToSecureString()).Deserialize(xml, true);

    private ConnectionTreeModel Load() =>
        new XmlConnectionsLoader(_file) { AuthenticationRequestor = () => Password.ConvertToSecureString() }.Load();

    private static ConnectionTreeModel ChangedList()
    {
        XDocument document = XDocument.Parse(Write(Sample()));
        Node(document.Root, "srv").SetAttributeValue("SSHOptions", "-v");
        return Read(document.ToString());
    }

    private void WriteChangedFile()
    {
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(Sample());
        XDocument document = XDocument.Load(_file);
        Node(document.Root, "srv").SetAttributeValue("Hostname", "other.example");
        document.Save(_file);
    }

    private static string WithoutMark(string xml)
    {
        XDocument document = XDocument.Parse(xml);
        document.Root.SetAttributeValue("Protected", ProviderOf(document.Root).Encrypt("ThisIsProtected", Password.ConvertToSecureString()));
        return document.ToString();
    }

    private static DerivedKeyCryptographyProvider ProviderOf(XElement root) =>
        new(Convert.FromBase64String(root.Attribute("KdfSalt").Value), int.Parse(root.Attribute("KdfIterations").Value, CultureInfo.InvariantCulture));

    private static XElement Node(XElement root, string name) => root.Descendants("Node").Single(node => node.Attribute("Name").Value == name);

    private static RootNodeInfo MasterRoot(ConnectionTreeModel model) => model.RootNodes.OfType<RootNodeInfo>().First();

    private static ConnectionListContent ContentOf(ConnectionTreeModel model) => MasterRoot(model).Content;
}
