using System;
using System.IO;
using HuherkoRemote.Config.Settings;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings;

public class SettingsFolderMigratorTests
{
    private const string SamePath = "mRemoteNG_Url_same";
    private const string OtherPath = "mRemoteNG_Url_other";

    private string _root;
    private string _current;

    [SetUp]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), $"huherkofolder_{Guid.NewGuid():N}");
        _current = Path.Combine(_root, "Huherko", SamePath, "1.78.3.3800", "user.config");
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

        string copy = Path.Combine(_root, "Huherko", SamePath, "1.78.2.3784", "user.config");
        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(copy), Is.EqualTo(File.ReadAllText(newest)));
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
    public void TheSameInstallationPathComesBeforeANewerVersionElsewhere()
    {
        WriteOld(SamePath, "1.78.2.3700");
        WriteOld(OtherPath, "1.78.2.3784");

        Assert.That(SettingsFolderMigrator.Copy(_current), Does.Contain(SamePath));
    }

    [Test]
    public void AnotherInstallationPathIsUsedIfThereIsNoneAtTheSame()
    {
        WriteOld(OtherPath, "1.78.2.3784");

        SettingsFolderMigrator.Copy(_current);

        Assert.That(File.Exists(Path.Combine(_root, "Huherko", SamePath, "1.78.2.3784", "user.config")), Is.True);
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
        Write(Path.Combine(_root, "Huherko", SamePath, "1.78.3.3790", "user.config"));

        Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);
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
        string copy = Path.Combine(_root, "Huherko", SamePath, "1.78.2.3784", "user.config");
        Write(copy + ".tmp");

        SettingsFolderMigrator.Copy(_current);

        Assert.That(File.ReadAllText(copy), Is.EqualTo(File.ReadAllText(old)));
        Assert.That(File.Exists(copy + ".tmp"), Is.False);
    }

    [Test]
    public void ALaterVersionIsNotUsed()
    {
        WriteOld(SamePath, "1.79.0.4000");

        Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);
    }

    [Test]
    public void AFirstInstallHasNothingToCopy() => Assert.That(SettingsFolderMigrator.Copy(_current), Is.Null);

    private string WriteOld(string application, string version, string company = "Profi-KOM_Ltd.") =>
        Write(Path.Combine(_root, company, application, version, "user.config"));

    private static string Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"<configuration>{path}</configuration>");
        return path;
    }
}
