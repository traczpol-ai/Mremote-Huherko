using System;
using System.IO;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DataProviders;

public class FileBackupPrunerTests
{
    private FileBackupPruner _fileBackupPruner;
    private string _testFilePath;
    private string _testFileDirectory;

    [SetUp]
    public void Setup()
    {
        _testFilePath = FileTestHelpers.NewTempFilePath();
        _testFileDirectory = Path.GetDirectoryName(_testFilePath);
        _fileBackupPruner = new FileBackupPruner();
    }

    [TearDown]
    public void Teardown()
    {
        if (Directory.Exists(_testFileDirectory))
            Directory.Delete(_testFileDirectory, true);
    }

    [Test]
    public void PruneBackupFiles_WithPathTraversal_ThrowsArgumentException()
    {
        string maliciousPath = @"..\..\..\Windows\System32\config.xml";
        Assert.Throws<ArgumentException>(() => _fileBackupPruner.PruneBackupFiles(maliciousPath, 5));
    }

    [Test]
    public void PruneBackupFiles_WithForwardSlashTraversal_ThrowsArgumentException()
    {
        string maliciousPath = @"../../../etc/passwd";
        Assert.Throws<ArgumentException>(() => _fileBackupPruner.PruneBackupFiles(maliciousPath, 5));
    }

    [Test]
    public void PruneBackupFiles_WithValidPath_DoesNotThrow()
    {
        // Create the test file
        File.WriteAllText(_testFilePath, "test");
        
        Assert.DoesNotThrow(() => _fileBackupPruner.PruneBackupFiles(_testFilePath, 5));
    }

    [Test]
    public void ABackupInUseDoesNotStopThePruning()
    {
        string newest = CreateBackup(3);
        string inUse = CreateBackup(2);
        string oldest = CreateBackup(1);

        using (new FileStream(inUse, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.DoesNotThrow(() => _fileBackupPruner.PruneBackupFiles(_testFilePath, 1));

        Assert.That(File.Exists(newest), Is.True);
        Assert.That(File.Exists(inUse), Is.True);
        Assert.That(File.Exists(oldest), Is.False);

        _fileBackupPruner.PruneBackupFiles(_testFilePath, 1);
        Assert.That(File.Exists(inUse), Is.False);
    }

    private string CreateBackup(int day)
    {
        string path = string.Format(HuherkoRemote.Properties.OptionsBackupPage.Default.BackupFileNameFormat, _testFilePath, new DateTime(2026, 1, day));
        File.WriteAllText(path, "backup");
        return path;
    }
}
