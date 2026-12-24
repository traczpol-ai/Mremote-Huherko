using System;
using System.IO;
using System.Linq;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Connection;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

public class ConnectionsFileFormatCopyTests
{
    // The root of a file saved by 1.76; the copy is taken before the file is read, so a node is enough.
    private const string File26 =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
        "<mrng:Connections xmlns:mrng=\"http://mremoteng.org\" Name=\"Connections\" Export=\"false\" ConfVersion=\"2.6\">\r\n" +
        "  <Node Name=\"server\" Type=\"Connection\" Hostname=\"server.example\" />\r\n" +
        "</mrng:Connections>";

    private string _directory;
    private string _filePath;
    private string _copyPath;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "huherko-format-copy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "confCons.xml");
        _copyPath = _filePath + ".v2.6.bak";
    }

    [TearDown]
    public void Teardown()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, true);
    }

    [Test]
    public void FileInAnOlderFormatIsCopiedBeforeItIsSavedInTheNewOne()
    {
        File.WriteAllText(_filePath, File26);

        Save();

        Assert.That(File.ReadAllText(_copyPath), Is.EqualTo(File26));
        Assert.That(VersionOf(_filePath), Is.GreaterThan(new Version(2, 6)));
    }

    [Test]
    public void FileAlreadyInTheCurrentFormatIsNotCopied()
    {
        Save();
        Save();

        Assert.That(Directory.GetFiles(_directory).Where(f => f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)), Is.Empty);
    }

    [Test]
    public void ExistingCopyIsNeverReplaced()
    {
        File.WriteAllText(_copyPath, "first copy");
        File.WriteAllText(_filePath, File26);

        Save();

        Assert.That(File.ReadAllText(_copyPath), Is.EqualTo("first copy"));
    }

    [Test]
    public void DifferentExistingCopiesAreKeptAndAnotherOneIsMade()
    {
        File.WriteAllText(_copyPath, "first copy");
        File.WriteAllText(_filePath + ".v2.6-2.bak", "second copy");
        File.WriteAllText(_filePath, File26);

        Save();

        Assert.That(File.ReadAllText(_copyPath), Is.EqualTo("first copy"));
        Assert.That(File.ReadAllText(_filePath + ".v2.6-2.bak"), Is.EqualTo("second copy"));
        Assert.That(File.ReadAllText(_filePath + ".v2.6-3.bak"), Is.EqualTo(File26));
    }

    [Test]
    public void CopyThatAlreadyHoldsTheFileIsReused()
    {
        File.WriteAllText(_filePath, File26);
        File.Copy(_filePath, _copyPath);

        Save();

        Assert.That(FormatCopies(), Is.EqualTo(new[] { _copyPath }));
        Assert.That(File.ReadAllText(_copyPath), Is.EqualTo(File26));
    }

    [Test]
    public void CopyIsMadeWhenRollingBackupsAreTurnedOff()
    {
        int keepCount = HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileKeepCount;
        HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileKeepCount = 0;
        try
        {
            File.WriteAllText(_filePath, File26);

            Save();

            Assert.That(File.ReadAllText(_copyPath), Is.EqualTo(File26));
            Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(new[] { _filePath, _copyPath }));
        }
        finally
        {
            HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileKeepCount = keepCount;
        }
    }

    [Test]
    public void FileThatDoesNotSayItsFormatIsCopiedAsLegacy()
    {
        File.WriteAllText(_filePath, "encrypted whole by an old version");

        Save();

        Assert.That(File.ReadAllText(_filePath + ".vlegacy.bak"), Is.EqualTo("encrypted whole by an old version"));
    }

    [Test]
    public void EmptyFileNeedsNoCopy()
    {
        File.WriteAllText(_filePath, "");

        Save();

        Assert.That(FormatCopies(), Is.Empty);
        Assert.That(VersionOf(_filePath), Is.EqualTo(new Version(3, 0)));
    }

    [Test]
    public void FileIsNotOverwrittenWhenTheCopyCannotBeMade()
    {
        File.WriteAllText(_filePath, File26);
        Directory.CreateDirectory(_copyPath); // A directory holds the name of the copy.

        Exception error = Assert.Catch(() => Save());

        Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        Assert.That(File.ReadAllText(_filePath), Is.EqualTo(File26));
        Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _filePath }));
    }

    [Test]
    public void FailedSaveLeavesTheOriginalAndTheCopy()
    {
        File.WriteAllText(_filePath, File26);

        // Others may read the file but not replace it.
        using (new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Exception error = Assert.Catch(() => Save());
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }

        Assert.That(File.ReadAllText(_filePath), Is.EqualTo(File26));
        Assert.That(File.ReadAllText(_copyPath), Is.EqualTo(File26));
        Assert.That(Directory.GetFiles(_directory, "*.tmp"), Is.Empty);
    }

    [TestCase("2.6", "3.0", ".v2.6.bak")]
    [TestCase("2.9", "3.0", ".v2.9.bak")]
    [TestCase("2.6", "2.9", ".v2.6.bak")]
    [TestCase("3.0", "3.0", null)]
    [TestCase("3.0", "2.9", null)]
    [TestCase("3.1", "3.0", null)]
    public void CopyIsMadeOnlyWhenTheFormatGoesUp(string fileVersion, string newVersion, string expectedSuffix)
    {
        File.WriteAllText(_filePath, File26.Replace("ConfVersion=\"2.6\"", $"ConfVersion=\"{fileVersion}\""));

        string copy = ConnectionsFileFormatCopy.KeepIfUpgrading(_filePath, Version.Parse(newVersion));

        Assert.That(copy, Is.EqualTo(expectedSuffix == null ? null : _filePath + expectedSuffix));
        Assert.That(FormatCopies(), Has.Length.EqualTo(expectedSuffix == null ? 0 : 1));
    }

    [Test]
    public void MissingFileNeedsNoCopy()
    {
        Assert.That(ConnectionsFileFormatCopy.KeepIfUpgrading(_filePath, new Version(3, 0)), Is.Null);
        Assert.That(Directory.GetFiles(_directory), Is.Empty);
    }

    [Test]
    public void CopyIsKeptWhenTheRollingBackupsArePruned()
    {
        File.WriteAllText(_filePath, File26);
        Save();
        string rollingBackup = string.Format(HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileNameFormat, _filePath, DateTime.Now.AddMinutes(1));
        File.WriteAllText(rollingBackup, File26);

        new FileBackupPruner().PruneBackupFiles(_filePath, 0);

        Assert.That(File.Exists(rollingBackup), Is.False, "The pruning did not run.");
        Assert.That(File.Exists(_copyPath), Is.True);
    }

    [Test]
    public void CopyIsKeptWhenTheRollingBackupsAlsoEndInBak()
    {
        string format = HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileNameFormat;
        HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileNameFormat = "{0}.{1:yyyyMMdd-HHmmssffff}.bak";
        try
        {
            File.WriteAllText(_filePath, File26);
            Save();
            string rollingBackup = string.Format(HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileNameFormat, _filePath, DateTime.Now.AddMinutes(1));
            File.WriteAllText(rollingBackup, File26);

            new FileBackupPruner().PruneBackupFiles(_filePath, 0);

            Assert.That(File.Exists(rollingBackup), Is.False, "The pruning did not run.");
            Assert.That(File.Exists(_copyPath), Is.True);
        }
        finally
        {
            HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileNameFormat = format;
        }
    }

    [TestCase("confCons.xml.v2.6.bak", true)]
    [TestCase("CONFCONS.XML.V2.6.BAK", true)]
    [TestCase("confCons.xml.v10.12.bak", true)]
    [TestCase("confCons.xml.20261114-1200000000.bak", false)]
    [TestCase("confCons.xml.v2.6.1.bak", false)]
    [TestCase("confCons.xml.v.bak", false)]
    [TestCase("other.xml.v2.6.bak", false)]
    [TestCase("confCons.xml.v2.6.backup", false)]
    [TestCase("confCons.xml.vlegacy.bak", true)]
    [TestCase("confCons.xml.vLEGACY-2.bak", true)]
    [TestCase("confCons.xml.v2.6-2.bak", true)]
    [TestCase("confCons.xml.v2.9-100.bak", true)]
    [TestCase("confCons.xml.v2.6-1.bak", false)]
    [TestCase("confCons.xml.v2.6-x.bak", false)]
    [TestCase("confCons.xml.v2.6-.bak", false)]
    [TestCase("confCons.xml.vlegacy-.bak", false)]
    [TestCase("confCons.xml.vlegacyx.bak", false)]
    [TestCase("confCons.xml.v-2.bak", false)]
    public void OnlyFormatCopiesOfTheFileAreRecognised(string candidate, bool expected)
    {
        Assert.That(ConnectionsFileFormatCopy.IsCopyOf(_filePath, Path.Combine(_directory, candidate)), Is.EqualTo(expected));
    }

    [TestCase("<Connections ConfVersion=\"2.6\" />", "2.6")]
    [TestCase("<Connections ConfVersion=\"2,6\" />", "2.6")]
    [TestCase("<?xml version=\"1.0\" encoding=\"utf-8\"?><mrng:Connections xmlns:mrng=\"http://mremoteng.org\" FullFileEncryption=\"true\" ConfVersion=\"2.9\">encrypted</mrng:Connections>", "2.9")]
    [TestCase("<Connections />", null)]
    [TestCase("encrypted whole by an old version", null)]
    [TestCase("", null)]
    public void VersionIsReadFromTheRootElement(string content, string expected)
    {
        Version version = ConnectionsFileFormatCopy.ReadVersion(new StringReader(content));

        Assert.That(version, Is.EqualTo(expected == null ? null : Version.Parse(expected)));
    }

    private void Save()
    {
        ConnectionTreeModel model = new();
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "server", Hostname = "server.example" });
        model.AddRootNode(root);
        new XmlConnectionsSaver(_filePath, new SaveFilter()).Save(model);
    }

    private string[] FormatCopies() =>
        Directory.GetFiles(_directory).Where(f => ConnectionsFileFormatCopy.IsCopyOf(_filePath, f)).ToArray();

    private static Version VersionOf(string filePath)
    {
        using StreamReader reader = File.OpenText(filePath);
        return ConnectionsFileFormatCopy.ReadVersion(reader);
    }
}
