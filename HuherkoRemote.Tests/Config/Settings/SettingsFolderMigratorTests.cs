using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HuherkoRemote.App.Initialization;
using HuherkoRemote.Config.Settings;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings;

public class SettingsFolderMigratorTests
{
    private const string AppFolder = "HuherkoRemote_Url_new";
    private const string SamePath = "mRemoteNG_Url_one";
    private const string OtherPath = "mRemoteNG_Url_other";

    private string _root;
    private string _current;
    private EarlierPaths _paths;

    [SetUp]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), $"huherkofolder_{Guid.NewGuid():N}");
        _current = Path.Combine(_root, "Huherko", AppFolder, "1.0.0.20", "user.config");
        _paths = new EarlierPaths(Path.Combine(_root, "roaming", "mRemoteNG Connection Manager"),
                                  Path.Combine(_root, "local", "mRemoteNG Connection Manager"),
                                  Path.Combine(_root, "roaming", "Huherko Remote"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void Teardown() => Directory.Delete(_root, true);

    [Test]
    public void TheNewestEarlierVersionIsCopiedAndTheOldFolderIsLeftAsItIs()
    {
        WriteOld(SamePath, "1.77.3.1784");
        string newest = WriteOld(SamePath, "1.78.2.3784");

        SettingsFolderMigrator.Copy(_current);

        string copy = Path.Combine(_root, "Huherko", AppFolder, "1.0.0.0", "user.config");
        Assert.Multiple(() =>
        {
            Assert.That(XDocument.Load(copy).Root!.Value, Is.EqualTo(XDocument.Load(newest).Root!.Value));
            Assert.That(SettingsUpgrader.HasEarlierVersion(_current), Is.True);
            Assert.That(File.Exists(_current), Is.False);
        });
    }

    // Windows leaves the dot at the end of "Profi-KOM_Ltd." out of the folder name.
    [Test]
    public void TheFolderHasTheNameThatWindowsGaveIt()
    {
        WriteOld(SamePath, "1.78.2.3784");

        Assert.That(Directory.Exists(Path.Combine(_root, "Profi-KOM_Ltd")), Is.True);
        Assert.That(Directory.GetDirectories(_root), Has.Exactly(1).EndsWith("Profi-KOM_Ltd"));
    }

    [Test]
    public void TheNewestVersionOfAllInstallationsIsUsed()
    {
        WriteOld(SamePath, "1.78.2.3700");
        WriteOld(OtherPath, "1.78.2.3784");

        Assert.That(SettingsFolderMigrator.Copy(_current), Does.Contain(OtherPath));
    }

    [Test]
    public void OptionsOfVersion177AreFoundToo()
    {
        WriteOld(OtherPath, "1.77.3.1784", "mRemoteNG");

        Assert.That(SettingsFolderMigrator.Copy(_current), Does.Contain("1.77.3.1784"));
    }

    // mRemoteNG 1.76 has its options in another form, which Settings176Importer reads.
    [Test]
    public void OptionsOfVersion176AreNotCopied()
    {
        WriteOld("mRemoteNG.exe_Url_old", "1.76.20.24669", "mRemoteNG");

        Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);
    }

    [Test]
    public void NothingIsCopiedOverOptionsOfAnEarlierHuherkoRemote()
    {
        WriteOld(SamePath, "1.78.2.3784");
        Write(Path.Combine(_root, "Huherko", AppFolder, "1.0.0.19", "user.config"));
        // Somebody tried a development build again, after the options had been taken over.
        WriteOwn("1.78.3.3790");

        Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);

        // Otherwise a version above 1.78 would take the options of the development build later.
        Assert.That(Directory.GetDirectories(Path.Combine(_root, "Huherko", AppFolder)).Select(Path.GetFileName),
            Is.EquivalentTo(new[] { "1.0.0.19", "development-1.78.3.3790" }));
    }

    [Test]
    public void TheOptionsOfTheLastDevelopmentBuildComeBeforeThoseOfTheOriginalProject()
    {
        WriteOld(SamePath, "1.79.0.4000");
        // What the development builds themselves had copied from mRemoteNG
        WriteOwn("1.0.0.0");
        WriteOwn("1.78.2.3784");
        WriteOwn("1.78.3.3790");
        string latest = WriteOwn("1.78.3.3800");
        string expected = File.ReadAllText(latest);

        Assert.That(SettingsFolderMigrator.Copy(_current), Is.EqualTo(latest));

        string app = Path.Combine(_root, "Huherko", AppFolder);
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(Path.Combine(app, "1.0.0.0", "user.config")), Is.EqualTo(expected));
            Assert.That(SettingsUpgrader.HasEarlierVersion(_current), Is.True);
            Assert.That(Directory.GetDirectories(app).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { "1.0.0.0", "development-1.78.2.3784", "development-1.78.3.3790", "development-1.78.3.3800" }));
            Assert.That(File.ReadAllText(Path.Combine(app, "development-1.78.3.3800", "user.config")), Is.EqualTo(expected), "Nothing is lost.");
        });

        // A start that stopped before the upgrade was saved
        Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);
        Assert.That(File.ReadAllText(Path.Combine(app, "1.0.0.0", "user.config")), Is.EqualTo(expected));
    }

    [Test]
    public void ALockedFolderOfADevelopmentBuildIsTriedAgain()
    {
        string latest = WriteOwn("1.78.3.3800");

        using (new FileStream(latest, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.That(() => SettingsFolderMigrator.Copy(_current), Throws.InstanceOf<IOException>());

        Assert.That(SettingsFolderMigrator.Copy(_current), Is.EqualTo(latest));
    }

    // The start after a failed copy: the one before has saved its default options.
    [Test]
    public void OptionsSavedByAStartWithoutTheOldOnesDoNotPreventTheCopy()
    {
        WriteOld(SamePath, "1.78.2.3784");
        Write(_current);

        Assert.That(SettingsFolderMigrator.Copy(_current), Does.Contain("1.78.2.3784"));
    }

    [Test]
    public void ALockedFileLeavesNothingBehindAndIsCopiedLater()
    {
        string old = WriteOld(SamePath, "1.78.2.3784");

        using (new FileStream(old, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.That(() => SettingsFolderMigrator.Copy(_current), Throws.InstanceOf<IOException>());

        Assert.That(SettingsUpgrader.HasEarlierVersion(_current), Is.False);
        Assert.That(SettingsFolderMigrator.Copy(_current), Does.EndWith(Path.Combine(SamePath, "1.78.2.3784", "user.config")));
    }

    [Test]
    public void TheRestOfAnInterruptedCopyIsReplaced()
    {
        string old = WriteOld(SamePath, "1.78.2.3784");
        string copy = Path.Combine(_root, "Huherko", AppFolder, "1.0.0.0", "user.config");
        Write(copy + ".tmp");

        SettingsFolderMigrator.Copy(_current);

        Assert.That(XDocument.Load(copy).Root!.Value, Is.EqualTo(XDocument.Load(old).Root!.Value));
        Assert.That(File.Exists(copy + ".tmp"), Is.False);
    }

    // mRemoteNG is another product, so its version can be higher. The upgrade of the settings only looks at lower ones.
    [Test]
    public void OptionsOfAHigherVersionAreFoundByTheUpgrade()
    {
        WriteOld(SamePath, "1.79.0.4000");

        Assert.That(SettingsFolderMigrator.Copy(_current), Does.Contain("1.79.0.4000"));
        Assert.That(SettingsUpgrader.HasEarlierVersion(_current), Is.True);
    }

    [Test]
    public void SectionsGetTheNewNamespaceAndValuesStay()
    {
        string old = WriteOld(SamePath, "1.78.2.3784");
        File.WriteAllText(old, """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
                <configSections>
                    <sectionGroup name="userSettings">
                        <section name="mRemoteNG.Properties.OptionsDBsPage" type="System.Configuration.ClientSettingsSection" />
                    </sectionGroup>
                </configSections>
                <userSettings>
                    <mRemoteNG.Properties.OptionsDBsPage>
                        <setting name="SQLPassword" serializeAs="String"><value>dpapi:mRemoteNG.Properties.abc=</value></setting>
                        <setting name="SQLDatabaseName" serializeAs="String"><value>mRemoteNG</value></setting>
                    </mRemoteNG.Properties.OptionsDBsPage>
                </userSettings>
            </configuration>
            """);

        XDocument copy = Copy();

        XElement section = copy.Root!.Element("userSettings")!.Element("HuherkoRemote.Properties.OptionsDBsPage");
        Assert.That(section, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That((string)copy.Descendants("section").Single().Attribute("name"), Is.EqualTo("HuherkoRemote.Properties.OptionsDBsPage"));
            Assert.That(Value(copy, "SQLPassword"), Is.EqualTo("dpapi:mRemoteNG.Properties.abc="));
            Assert.That(Value(copy, "SQLDatabaseName"), Is.EqualTo("mRemoteNG"));
        });
    }

    [Test]
    public void PathsLeadToTheCopies()
    {
        string plugins = Directory.CreateDirectory(Path.Combine(_root, "program", "Plugins")).FullName;
        string ownPlugins = Directory.CreateDirectory(Path.Combine(_root, "own plugins")).FullName;
        Write(Path.Combine(_root, "program", "mRemoteNG.exe"));
        Write(Path.Combine(_paths.EarlierRoaming, "confCons.xml"));
        Write(Path.Combine(_paths.Current, "confCons.xml"));
        string old = WriteOld(SamePath, "1.78.2.3784");
        File.WriteAllText(old, Options(
            ("ConnectionFilePath", Path.Combine(_paths.EarlierRoaming, "confCons.xml")),
            ("BackupLocation", Path.Combine(_root, "team", "confCons.xml")),
            ("LogFilePath", Path.Combine(_paths.EarlierLocal, "mRemoteNG Connection Manager.log")),
            ("PluginFolderPath", plugins + ";" + ownPlugins)));

        XDocument copy = Copy();

        Assert.Multiple(() =>
        {
            Assert.That(Value(copy, "ConnectionFilePath"), Is.EqualTo(Path.Combine(_paths.Current, "confCons.xml")));
            Assert.That(Value(copy, "BackupLocation"), Is.EqualTo(Path.Combine(_root, "team", "confCons.xml")));
            Assert.That(Value(copy, "LogFilePath"), Is.Null);
            Assert.That(Value(copy, "PluginFolderPath"), Is.EqualTo(ownPlugins));
        });
    }

    // Otherwise Huherko Remote would save into the folder of mRemoteNG.
    [Test]
    public void APathWithoutACopyIsLeftOut()
    {
        string old = WriteOld(SamePath, "1.78.2.3784");
        File.WriteAllText(old, Options(
            ("ConnectionFilePath", Path.Combine(_paths.EarlierRoaming, "confCons.xml")),
            ("PluginFolderPath", Path.Combine(_root, "uninstalled", "Plugins"))));

        XDocument copy = Copy();

        Assert.That(Value(copy, "ConnectionFilePath"), Is.Null);
        Assert.That(Value(copy, "PluginFolderPath"), Is.Null);
    }

    [Test]
    public void AFirstInstallHasNothingToCopy() => Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);

    private XDocument Copy()
    {
        SettingsFolderMigrator.Copy(_current, _paths);
        return XDocument.Load(Path.Combine(_root, "Huherko", AppFolder, "1.0.0.0", "user.config"));
    }

    private static string Options(params (string Name, string Value)[] values) =>
        new XElement("configuration", new XElement("userSettings", new XElement("mRemoteNG.Properties.Settings",
            values.Select(v => new XElement("setting", new XAttribute("name", v.Name), new XElement("value", v.Value)))))).ToString();

    private static string Value(XDocument options, string name) =>
        options.Descendants("setting").SingleOrDefault(setting => (string)setting.Attribute("name") == name)?.Element("value")!.Value;

    private string WriteOwn(string version) => Write(Path.Combine(_root, "Huherko", AppFolder, version, "user.config"));

    private string WriteOld(string application, string version, string company = "Profi-KOM_Ltd.") =>
        Write(Path.Combine(_root, company, application, version, "user.config"));

    private static string Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"<configuration>{path}</configuration>");
        return path;
    }
}
