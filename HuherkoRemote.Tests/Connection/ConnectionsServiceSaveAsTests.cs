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

// After "Save as" the edits go to the new file, so the next start has to open that one as well.
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class ConnectionsServiceSaveAsTests
{
    private static ConnectionsService Service => Runtime.ConnectionsService;

    private string _directory;
    private string _firstFile;
    private string _secondFile;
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

        _directory = Path.Combine(Path.GetTempPath(), "huherko-save-as-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _firstFile = Path.Combine(_directory, "a.xml");
        _secondFile = Path.Combine(_directory, "b.xml");
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "before" });
        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        new XmlConnectionsSaver(_firstFile, new SaveFilter()).Save(model);
        // As an import, so that the PuTTY sessions of the machine stay out of the tree.
        Service.LoadConnections(false, true, _firstFile);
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
    public void TheNextStartOpensTheFileThatWasSavedAs()
    {
        Assert.That(Service.SaveConnectionsAs(_secondFile), Is.True);
        Service.ConnectionTreeModel.GetRecursiveChildList().Single().Name = "after";
        Service.SaveConnections();

        string startupFile = Service.GetStartupConnectionFileName();
        Assert.That(startupFile, Is.EqualTo(_secondFile));
        Assert.That(File.ReadAllText(startupFile), Does.Contain("Name=\"after\""));
        Assert.That(File.ReadAllText(_firstFile), Does.Contain("Name=\"before\""));
    }

    [Test]
    public void AFileThatCannotBeWrittenDoesNotBecomeTheStartupFile()
    {
        // A folder in its place makes writing the file fail.
        Directory.CreateDirectory(_secondFile);

        Assert.That(Service.SaveConnectionsAs(_secondFile), Is.False);

        Assert.That(Service.GetStartupConnectionFileName(), Is.EqualTo(_firstFile));
        Assert.That(Service.ConnectionFileName, Is.EqualTo(_firstFile));
    }
}
