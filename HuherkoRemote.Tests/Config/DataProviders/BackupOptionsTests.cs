using System;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DataProviders;

// What the user sets on the backup page of the options has to happen, and no setting may stop
// the connections from being saved.
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class BackupOptionsTests
{
    private const string DefaultFormat = "{0}.{1:yyyyMMdd-HHmmssffff}.backup";

    private static OptionsBackupPage Options => OptionsBackupPage.Default;
    private static ConnectionsService Service => Runtime.ConnectionsService;

    private string _directory;
    private string _backupFolder;
    private string _filePath;
    private string _format;
    private string _location;
    private int _keepCount;
    private bool _onSave;
    private bool _onEdit;
    private bool _onExit;

    [SetUp]
    public void Setup()
    {
        _format = Options.BackupFileNameFormat;
        _location = Options.BackupLocation;
        _keepCount = Options.BackupFileKeepCount;
        _onSave = Options.BackupConnectionsOnSave;
        _onEdit = Options.BackupConnectionsOnEdit;
        _onExit = Options.BackupConnectionsOnExit;
        Options.BackupFileNameFormat = DefaultFormat;
        Options.BackupLocation = "";
        Options.BackupFileKeepCount = 10;
        Options.BackupConnectionsOnSave = Options.BackupConnectionsOnEdit = Options.BackupConnectionsOnExit = true;

        _directory = FileTestHelpers.GetTestSpecificTempDirectory();
        _backupFolder = Path.Combine(_directory, "backups");
        Directory.CreateDirectory(_backupFolder);
        _filePath = Path.Combine(_directory, "confCons.xml");
    }

    [TearDown]
    public void Teardown()
    {
        Options.BackupFileNameFormat = _format;
        Options.BackupLocation = _location;
        Options.BackupFileKeepCount = _keepCount;
        Options.BackupConnectionsOnSave = _onSave;
        Options.BackupConnectionsOnEdit = _onEdit;
        Options.BackupConnectionsOnExit = _onExit;
        Directory.Delete(_directory, true);
    }

    [TestCase("{0}.bak")]
    [TestCase("{0}")]
    [TestCase("")]
    [TestCase("{2}")]
    [TestCase("{0}.{1:HH:mm}.bak")]
    [TestCase("{0}.{1:yyyyMMdd}.bak")]
    [TestCase("{1:yyyyMMdd-HHmmssffff} {0}")]
    public void ANameFormatNeverStopsTheConnectionsFromBeingSaved(string format)
    {
        Options.BackupFileNameFormat = format;

        foreach (string name in new[] { "first", "second", "third" })
            new XmlConnectionsSaver(_filePath, new SaveFilter()).Save(ModelWith(name));

        Assert.That(File.ReadAllText(_filePath), Does.Contain("Name=\"third\""));
        string[] backups = FilesBeside();
        Assert.That(backups, Has.Length.EqualTo(2));
        Assert.That(string.Concat(backups.Select(File.ReadAllText)), Does.Contain("Name=\"first\"").And.Contain("Name=\"second\""));
    }

    [TestCase("{0}.{1:yyyyMMdd}.bak")]
    [TestCase("{0}{1:yyyyMMdd-HHmmssffff}")]
    [TestCase(DefaultFormat)]
    public void PruningKeepsTheNewestBackupsAndEveryOtherFile(string format)
    {
        Options.BackupFileNameFormat = format;
        string mine = Path.Combine(_directory, "confCons.xml.mine.bak");
        File.WriteAllText(mine, "mine");
        foreach (string content in new[] { "1", "2", "3", "4" })
        {
            File.WriteAllText(_filePath, content);
            new FileBackupCreator().CreateBackupFile(_filePath);
            Thread.Sleep(5);
        }

        new FileBackupPruner().PruneBackupFiles(_filePath, 2);

        Assert.That(File.ReadAllText(_filePath), Is.EqualTo("4"));
        Assert.That(File.Exists(mine), Is.True);
        Assert.That(FilesBeside().Where(file => file != mine).Select(File.ReadAllText), Is.EquivalentTo(new[] { "3", "4" }));
    }

    [Test]
    public void BackupsGoToTheChosenFolderAndArePrunedThere()
    {
        Options.BackupLocation = _backupFolder;
        for (int i = 0; i < 4; i++)
        {
            File.WriteAllText(_filePath, i.ToString());
            new FileBackupCreator().CreateBackupFile(_filePath);
            Thread.Sleep(5);
        }

        new FileBackupPruner().PruneBackupFiles(_filePath, 2);

        Assert.That(FilesBeside(), Is.Empty);
        Assert.That(FilesInBackupFolder().Select(File.ReadAllText), Is.EquivalentTo(new[] { "2", "3" }));
    }

    [Test]
    public void FilesWithTheSameNameDoNotPushOutEachOthersBackups()
    {
        Options.BackupLocation = _backupFolder;
        string other = Path.Combine(_directory, "other", "confCons.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(_filePath, "one");
        File.WriteAllText(other, "two");
        new FileBackupCreator().CreateBackupFile(_filePath);
        new FileBackupCreator().CreateBackupFile(other);

        new FileBackupPruner().PruneBackupFiles(_filePath, 1);
        new FileBackupPruner().PruneBackupFiles(other, 1);

        Assert.That(FilesInBackupFolder().Select(File.ReadAllText), Is.EquivalentTo(new[] { "one", "two" }));
    }

    [Test]
    public void ABackupIsMadeBesideTheFileWhileTheChosenFolderIsMissing()
    {
        Options.BackupLocation = Path.Combine(_directory, "not connected");
        File.WriteAllText(_filePath, "content");

        Assert.DoesNotThrow(() => new FileBackupCreator().CreateBackupFile(_filePath));

        Assert.That(FilesBeside(), Has.Length.EqualTo(1));
        Assert.That(Directory.Exists(Options.BackupLocation), Is.False);
    }

    [Test]
    public void ThePathOfAConnectionsFileFromAnEarlierVersionIsNoBackupFolder()
    {
        File.WriteAllText(_filePath, "content");
        Options.BackupLocation = _filePath;

        new FileBackupCreator().CreateBackupFile(_filePath);

        Assert.That(FilesBeside(), Has.Length.EqualTo(1));
        using BackupPage page = new();
        page.ApplyLanguage();
        page.LoadSettings();
        Assert.That(page.Controls.Find("txtConnectionsBackupPath", true).Single().Text, Is.Empty);
    }

    [TestCase(ConnectionsSaveReason.Save, true, false, false)]
    [TestCase(ConnectionsSaveReason.Edit, false, true, false)]
    [TestCase(ConnectionsSaveReason.Exit, false, false, true)]
    public void ABackupIsMadeOnlyForTheReasonsThatAreTurnedOn(ConnectionsSaveReason reason, bool onSave, bool onEdit, bool onExit)
    {
        new XmlConnectionsSaver(_filePath, new SaveFilter()).Save(ModelWith("first"));

        (Options.BackupConnectionsOnSave, Options.BackupConnectionsOnEdit, Options.BackupConnectionsOnExit) = (!onSave, !onEdit, !onExit);
        new XmlConnectionsSaver(_filePath, new SaveFilter(), reason).Save(ModelWith("second"));
        Assert.That(FilesBeside(), Is.Empty);

        (Options.BackupConnectionsOnSave, Options.BackupConnectionsOnEdit, Options.BackupConnectionsOnExit) = (onSave, onEdit, onExit);
        new XmlConnectionsSaver(_filePath, new SaveFilter(), reason).Save(ModelWith("third"));
        Assert.That(FilesBeside().Select(File.ReadAllText).Single(), Does.Contain("Name=\"second\""));
    }

    [Test]
    public void TheServicePassesTheReasonOnAndBacksUpTheFinalStateAtExitOnce()
    {
        bool wasLoaded = Service.IsConnectionsFileLoaded;
        object model = Service.ConnectionTreeModel;
        object fileName = Service.ConnectionFileName;
        string filePathSetting = OptionsConnectionsPage.Default.ConnectionFilePath;
        bool customLocation = Options.LoadConsFromCustomLocation;
        try
        {
            new XmlConnectionsSaver(_filePath, new SaveFilter()).Save(ModelWith("first"));
            Options.BackupLocation = _backupFolder;
            // As an import, so that the PuTTY sessions of the machine stay out of the tree.
            Service.LoadConnections(false, true, _filePath);
            Assert.That(Options.BackupLocation, Is.EqualTo(_backupFolder), "Opening a file replaced the backup folder.");
            Options.BackupConnectionsOnSave = Options.BackupConnectionsOnEdit = false;

            Service.ConnectionTreeModel.GetRecursiveChildList().Single().Name = "last";
            Service.SaveConnections();
            using (Service.BatchedSavingContext())
                Service.SaveConnections(ConnectionsSaveReason.Edit);
            Assert.That(FilesInBackupFolder(), Is.Empty);

            Service.BackUpAtExit();
            Service.BackUpAtExit();
            Assert.That(FilesInBackupFolder().Select(File.ReadAllText).Single(), Does.Contain("Name=\"last\""));
        }
        finally
        {
            Service.IsConnectionsFileLoaded = wasLoaded;
            typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionTreeModel))!.SetValue(Service, model);
            typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionFileName))!.SetValue(Service, fileName);
            OptionsConnectionsPage.Default.ConnectionFilePath = filePathSetting;
            Options.LoadConsFromCustomLocation = customLocation;
        }
    }

    private string[] FilesBeside() => Directory.GetFiles(_directory).Where(file => file != _filePath).ToArray();

    private string[] FilesInBackupFolder() => Directory.GetFiles(_backupFolder, "*", SearchOption.AllDirectories);

    private static ConnectionTreeModel ModelWith(string name)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = name });
        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        return model;
    }
}
