using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Xml.Linq;
using HuherkoRemote.App.Initialization;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Security;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

[SupportedOSPlatform("windows")]
public class EarlierDataImporterTests
{
    private string _root;
    private EarlierPaths _paths;

    private string Roaming => _paths.EarlierRoaming;
    private string Local => _paths.EarlierLocal;
    private string Current => _paths.Current;

    [SetUp]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), $"huherko_import_{Guid.NewGuid():N}");
        _paths = new EarlierPaths(
            Path.Combine(_root, "Roaming", "mRemoteNG Connection Manager"),
            Path.Combine(_root, "Local", "mRemoteNG Connection Manager"),
            Path.Combine(_root, "Roaming", "Huherko Remote"));
        Directory.CreateDirectory(Path.Combine(_root, "Roaming"));
    }

    [TearDown]
    public void Teardown() => Directory.Delete(_root, true);

    [Test]
    public void EveryFileIsCopiedAndTheOriginalsStay()
    {
        string[] names =
        [
            "confCons.xml", "confCons.xml.20260101-1200000000.backup", "confCons.xml.v2.9.bak", "extApps.xml", "pnlLayout.xml",
            "credentialRepositories.xml", "ssh-transfer-known-hosts", @"Themes\mine.vstheme", "mremoteng.settings.db",
            "mremoteng.keystore.json", "mremoteng.dpapi.bin"
        ];
        foreach (string name in names) Write(Roaming, name, "<content name=\"" + name + "\" />");
        string before = Fingerprint(Roaming);

        int copied = EarlierDataImporter.Import(_paths);

        Assert.Multiple(() =>
        {
            Assert.That(copied, Is.EqualTo(names.Length));
            foreach (string name in names)
            {
                string copy = Path.Combine(Current, name.Replace("mremoteng.", "HuherkoRemote."));
                Assert.That(File.ReadAllBytes(copy), Is.EqualTo(File.ReadAllBytes(Path.Combine(Roaming, name))), name);
            }

            Assert.That(Fingerprint(Roaming), Is.EqualTo(before));
            Assert.That(File.Exists(Path.Combine(Current, EarlierDataImporter.NoteFileName)), Is.True);
        });
    }

    [Test]
    public void NothingIsCopiedIfHuherkoRemoteHasData()
    {
        Write(Roaming, "confCons.xml", "old");
        Write(Roaming, "extApps.xml", "old");
        Write(Current, "confCons.xml", "new");

        Assert.That(EarlierDataImporter.Import(_paths), Is.Zero);
        Assert.That(Directory.GetFiles(Current), Has.Length.EqualTo(1));
        Assert.That(File.ReadAllText(Path.Combine(Current, "confCons.xml")), Is.EqualTo("new"));
    }

    [Test]
    public void AnEmptyFolderDoesNotPreventTheCopy()
    {
        Write(Roaming, "confCons.xml", "old");
        Directory.CreateDirectory(Current);

        Assert.That(EarlierDataImporter.Import(_paths), Is.EqualTo(1));
    }

    [Test]
    public void WithoutDataOfMRemoteNothingIsCreated()
    {
        Write(Local, "mRemoteNG Connection Manager.log", "log");
        Write(Local, "mRemoteNG Connection Manager.log.1", "log");

        Assert.That(EarlierDataImporter.Import(_paths), Is.Zero);
        Assert.That(Directory.Exists(Current), Is.False);
    }

    [Test]
    public void TheRestOfAnInterruptedCopyIsReplaced()
    {
        Write(Roaming, "confCons.xml", "complete");
        Write(Current + ".import", "confCons.xml", "comp");
        Write(Current + ".import", "gone.xml", "deleted in mRemoteNG since then");

        EarlierDataImporter.Import(_paths);

        Assert.That(File.ReadAllText(Path.Combine(Current, "confCons.xml")), Is.EqualTo("complete"));
        Assert.That(File.Exists(Path.Combine(Current, "gone.xml")), Is.False);
        Assert.That(Directory.Exists(Current + ".import"), Is.False);
    }

    [Test]
    public void ALockedFileLeavesNothingBehindAndTheNextStartTriesAgain()
    {
        Write(Roaming, "confCons.xml", "connections");
        Write(Roaming, "extApps.xml", "tools");

        using (new FileStream(Path.Combine(Roaming, "extApps.xml"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.That(() => EarlierDataImporter.Import(_paths), Throws.InstanceOf<IOException>());

        Assert.That(Directory.Exists(Current), Is.False);
        Assert.That(EarlierDataImporter.Import(_paths), Is.EqualTo(2));
    }

    [Test]
    public void AReadOnlyFileGetsACopyThatCanBeChanged()
    {
        Write(Roaming, "confCons.xml", "connections");
        File.SetAttributes(Path.Combine(Roaming, "confCons.xml"), FileAttributes.ReadOnly);
        try
        {
            EarlierDataImporter.Import(_paths);

            Assert.That(File.GetAttributes(Path.Combine(Current, "confCons.xml")) & FileAttributes.ReadOnly, Is.EqualTo(FileAttributes.None));
        }
        finally
        {
            File.SetAttributes(Path.Combine(Roaming, "confCons.xml"), FileAttributes.Normal);
        }
    }

    // mRemoteNG opens the connections file in %LOCALAPPDATA% if there is one, and the other files in %APPDATA%.
    [Test]
    public void BothConnectionsFilesAreKept()
    {
        Write(Roaming, "confCons.xml", "roaming");
        Write(Roaming, "extApps.xml", "roaming");
        Write(Local, "confCons.xml", "local");
        Write(Local, "extApps.xml", "local");

        Assert.That(EarlierDataImporter.Import(_paths), Is.EqualTo(4));

        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(Path.Combine(Current, "confCons.xml")), Is.EqualTo("local"));
            Assert.That(File.ReadAllText(Path.Combine(Current, "confCons.roaming.xml")), Is.EqualTo("roaming"));
            Assert.That(File.ReadAllText(Path.Combine(Current, "extApps.xml")), Is.EqualTo("roaming"));
            Assert.That(File.ReadAllText(Path.Combine(Current, "extApps.local.xml")), Is.EqualTo("local"));
            Assert.That(_paths.FindCopy(Path.Combine(Local, "confCons.xml")), Is.EqualTo(Path.Combine(Current, "confCons.xml")));
            Assert.That(_paths.FindCopy(Path.Combine(Roaming, "confCons.xml")), Is.EqualTo(Path.Combine(Current, "confCons.roaming.xml")));
            Assert.That(_paths.FindCopy(Path.Combine(Local, "extApps.xml")), Is.EqualTo(Path.Combine(Current, "extApps.local.xml")));
        });
    }

    [Test]
    public void CredentialRepositoriesLeadToTheCopies()
    {
        string elsewhere = Path.Combine(_root, "team", "shared.xml");
        Write(Roaming, "mine.xml", "<Credentials />");
        Write(Roaming, "credentialRepositories.xml", new XElement("CredentialRepositories",
            new XElement("CredentialRepository", new XAttribute("Title", "mine"), new XAttribute("Source", Path.Combine(Roaming, "mine.xml"))),
            new XElement("CredentialRepository", new XAttribute("Title", "team"), new XAttribute("Source", elsewhere))).ToString());

        EarlierDataImporter.Import(_paths);

        string[] sources = XDocument.Load(Path.Combine(Current, "credentialRepositories.xml")).Descendants().Attributes("Source").Select(a => a.Value).ToArray();
        Assert.That(sources, Is.EqualTo(new[] { Path.Combine(Current, "mine.xml"), elsewhere }));
    }

    [Test]
    public void ProfilesOpenWithTheirPasswordAndLeadToTheCopies()
    {
        string password = "pass" + "word of the profile";
        string profileDatabase = Path.Combine(Roaming, "connections.profile.db");
        using (SqliteUserProfileStore store = new(Roaming, password.ConvertToSecureString()))
            store.AddProfile(store.Authenticate("Admin", password.ConvertToSecureString()), "Default", profileDatabase);
        File.Move(Path.Combine(Roaming, SqliteUserProfileStore.DatabaseFileName), Path.Combine(Roaming, "mremoteng.profiles.db"));
        string before = Fingerprint(Roaming);

        EarlierDataImporter.Import(_paths);

        Assert.That(Fingerprint(Roaming), Is.EqualTo(before));
        using SqliteUserProfileStore imported = new(Current);
        UserProfileSession session = imported.Authenticate("Admin", password.ConvertToSecureString());
        Assert.That(session, Is.Not.Null);
        Assert.That(imported.GetProfiles(session).Single().DatabasePath, Is.EqualTo(Path.Combine(Current, "connections.profile.db")));
        Assert.That(File.Exists(Path.Combine(Current, "connections.profile.db")), Is.True);
    }

    [Test]
    public void ThePortableEditionCopiesOnlyFilesWithTheOldName()
    {
        string folder = Path.Combine(_root, "portable");
        Write(folder, "mRemoteNG.exe", "program");
        Write(folder, "mRemoteNG.dll", "program");
        Write(folder, "confCons.xml", "connections");
        Write(folder, "mremoteng.settings.db", "database");
        Write(folder, "mremoteng.settings.db-wal", "log of the database");
        Write(folder, "mRemoteNG.settings", Settings(
            ("ConnectionFilePath", Path.Combine(folder, "confCons.xml")),
            ("LogFilePath", Path.Combine(folder, "mRemoteNG Connection Manager.log")),
            ("StartOnScreen", "3")));
        string before = Fingerprint(folder);

        Assert.That(EarlierDataImporter.ImportPortable(folder), Is.EqualTo(3));

        XDocument options = XDocument.Load(Path.Combine(folder, "HuherkoRemote.settings"));
        Assert.Multiple(() =>
        {
            Assert.That(Value(options, "ConnectionFilePath"), Is.EqualTo(Path.Combine(folder, "confCons.xml")));
            Assert.That(Value(options, "LogFilePath"), Is.Null);
            Assert.That(Value(options, "StartOnScreen"), Is.EqualTo("3"));
            Assert.That(File.ReadAllText(Path.Combine(folder, "HuherkoRemote.settings.db")), Is.EqualTo("database"));
            Assert.That(File.ReadAllText(Path.Combine(folder, "HuherkoRemote.settings.db-wal")), Is.EqualTo("log of the database"));
            Assert.That(File.Exists(Path.Combine(folder, "HuherkoRemote.exe")), Is.False);
            Assert.That(File.Exists(Path.Combine(folder, "HuherkoRemote.dll")), Is.False);
        });

        foreach (string copy in Directory.GetFiles(folder, "HuherkoRemote.*")) File.Delete(copy);
        Assert.That(Fingerprint(folder), Is.EqualTo(before));
    }

    [Test]
    public void ThePortableEditionKeepsItsOwnOptions()
    {
        string folder = Path.Combine(_root, "portable");
        Write(folder, "mRemoteNG.settings", Settings(("StartOnScreen", "3")));
        Write(folder, "mremoteng.keystore.json", "old");
        Write(folder, "HuherkoRemote.settings", "new");

        Assert.That(EarlierDataImporter.ImportPortable(folder), Is.Zero);
        Assert.That(File.ReadAllText(Path.Combine(folder, "HuherkoRemote.settings")), Is.EqualTo("new"));
        Assert.That(File.Exists(Path.Combine(folder, "HuherkoRemote.keystore.json")), Is.False);
    }

    // The files were copied to the new program by hand. Writing into the old folder would change the data of mRemoteNG.
    [Test]
    public void ThePortableEditionOpensTheConnectionsBesideIt()
    {
        string old = Path.Combine(_root, "old");
        string folder = Path.Combine(_root, "portable");
        Write(old, "mRemoteNG.exe", "program");
        Write(old, "confCons.xml", "connections");
        Write(folder, "confCons.xml", "connections");
        Write(folder, "mRemoteNG.settings", Settings(("ConnectionFilePath", Path.Combine(old, "confCons.xml"))));

        Write(folder, "credentialRepositories.xml", "<Repositories><Repository Source=\"" + Path.Combine(old, "confCons.xml") + "\" /></Repositories>");

        EarlierDataImporter.ImportPortable(folder);

        Assert.That(Value(XDocument.Load(Path.Combine(folder, "HuherkoRemote.settings")), "ConnectionFilePath"),
                    Is.EqualTo(Path.Combine(folder, "confCons.xml")));
        Assert.That(File.ReadAllText(Path.Combine(folder, "credentialRepositories.xml")), Does.Not.Contain(old));
    }

    private static string Settings(params (string Name, string Value)[] values) =>
        new XElement("settings", new XElement("localSettings", values.Select(v => new XElement("setting", new XAttribute("name", v.Name), v.Value)))).ToString();

    private static string Value(XDocument options, string name) =>
        options.Descendants("setting").SingleOrDefault(setting => (string)setting.Attribute("name") == name)?.Value;

    private static void Write(string folder, string name, string content)
    {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>The name, time and content of every file.</summary>
    private static string Fingerprint(string folder) => string.Join("\n", new DirectoryInfo(folder)
        .EnumerateFiles("*", SearchOption.AllDirectories)
        .OrderBy(file => file.FullName, StringComparer.Ordinal)
        .Select(file => $"{file.FullName} {file.LastWriteTimeUtc.Ticks} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)))}"));
}
