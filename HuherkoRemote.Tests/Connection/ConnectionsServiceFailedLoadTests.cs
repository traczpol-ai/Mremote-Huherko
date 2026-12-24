using System;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection;

// Opening a file that cannot be read keeps the tree that is open. That tree has to stay saveable:
// while no file counts as loaded, saving does nothing and says nothing.
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class ConnectionsServiceFailedLoadTests
{
    private const string Damaged = "<?xml version=\"1.0\" encoding=\"utf-8\"?><Connections ConfVersion=\"3.0\"><Node";

    private static ConnectionsService Service => Runtime.ConnectionsService;

    private string _directory;
    private string _openFile;
    private bool _wasLoaded;
    private object _model;
    private object _fileName;
    private string _filePathSetting;
    private bool _customLocationSetting;
    private string _backupLocationSetting;

    [SetUp]
    public void Setup()
    {
        _wasLoaded = Service.IsConnectionsFileLoaded;
        _model = Service.ConnectionTreeModel;
        _fileName = Service.ConnectionFileName;
        _filePathSetting = OptionsConnectionsPage.Default.ConnectionFilePath;
        _customLocationSetting = OptionsBackupPage.Default.LoadConsFromCustomLocation;
        _backupLocationSetting = OptionsBackupPage.Default.BackupLocation;

        _directory = Path.Combine(Path.GetTempPath(), "huherko-failed-load-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _openFile = Path.Combine(_directory, "open.xml");
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "before" });
        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        new XmlConnectionsSaver(_openFile, new SaveFilter()).Save(model);
        // As an import, so that the PuTTY sessions of the machine stay out of the tree.
        Service.LoadConnections(false, true, _openFile);
    }

    [TearDown]
    public void Teardown()
    {
        Service.IsConnectionsFileLoaded = _wasLoaded;
        typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionTreeModel))!.SetValue(Service, _model);
        typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionFileName))!.SetValue(Service, _fileName);
        OptionsConnectionsPage.Default.ConnectionFilePath = _filePathSetting;
        OptionsBackupPage.Default.LoadConsFromCustomLocation = _customLocationSetting;
        OptionsBackupPage.Default.BackupLocation = _backupLocationSetting;
        Directory.Delete(_directory, true);
    }

    [Test]
    public void EditsAreStillSavedAfterAnotherFileCouldNotBeOpened()
    {
        string other = Path.Combine(_directory, "other.xml");
        File.WriteAllText(other, Damaged);

        Assert.That(() => Service.LoadConnections(false, true, other), Throws.Exception);
        Service.ConnectionTreeModel.GetRecursiveChildList().Single().Name = "after";
        Service.SaveConnections();

        Assert.That(File.ReadAllText(_openFile), Does.Contain("Name=\"after\""));
        Assert.That(File.ReadAllText(other), Is.EqualTo(Damaged));
    }

    [Test]
    public void ABatchSavesOnlyWhenASaveWasRequestedInIt()
    {
        int saves = 0;
        void CountSave(object sender, ConnectionsSavedEventArgs args) => saves++;
        Service.ConnectionsSaved += CountSave;
        try
        {
            using (Service.BatchedSavingContext())
            {
                Service.SaveConnections();
                Service.SaveConnections();
            }

            Assert.That(saves, Is.EqualTo(1));

            using (Service.BatchedSavingContext())
            {
            }

            Assert.That(saves, Is.EqualTo(1));
        }
        finally
        {
            Service.ConnectionsSaved -= CountSave;
        }
    }

    [Test]
    public void AFileThatIsDamagedWhenOpenedAgainIsNotOverwritten()
    {
        File.WriteAllText(_openFile, Damaged);

        Assert.That(() => Service.LoadConnections(false, true, _openFile), Throws.Exception);
        Service.SaveConnections();

        Assert.That(File.ReadAllText(_openFile), Is.EqualTo(Damaged));
    }
}
