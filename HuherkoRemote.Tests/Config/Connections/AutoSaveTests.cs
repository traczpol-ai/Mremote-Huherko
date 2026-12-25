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
using Timer = System.Windows.Forms.Timer;

namespace HuherkoRemote.Tests.Config.Connections;

[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class AutoSaveTests
{
    // The options page and the administrators' setting use the option of the backup page. The one
    // with the same name on the connections page is left over and must not decide.
    [TestCase(7, 0, true, 7 * 60000)]
    [TestCase(9999, 0, true, 9999 * 60000)]
    [TestCase(0, 5, false, null)]
    [TestCase(int.MaxValue, 0, true, 35791 * 60000)]
    public void TheTimerFollowsTheNumberOfMinutesInTheOptions(int minutes, int leftOverMinutes, bool enabled, int? interval)
    {
        int before = OptionsBackupPage.Default.AutoSaveEveryMinutes;
        int leftOverBefore = OptionsConnectionsPage.Default.AutoSaveEveryMinutes;
        using Timer timer = new();
        try
        {
            OptionsBackupPage.Default.AutoSaveEveryMinutes = minutes;
            OptionsConnectionsPage.Default.AutoSaveEveryMinutes = leftOverMinutes;

            AutoSaveTimer.ApplyOptions(timer);

            Assert.That(timer.Enabled, Is.EqualTo(enabled));
            if (interval != null)
                Assert.That(timer.Interval, Is.EqualTo(interval));
        }
        finally
        {
            timer.Stop();
            OptionsBackupPage.Default.AutoSaveEveryMinutes = before;
            OptionsConnectionsPage.Default.AutoSaveEveryMinutes = leftOverBefore;
        }
    }

    // Saving unchanged connections every few minutes would push the backups of real changes out.
    [Test]
    public void OnlyChangesSinceTheLastLoadOrSaveCount()
    {
        ConnectionsService service = Runtime.ConnectionsService;
        bool wasLoaded = service.IsConnectionsFileLoaded;
        object model = service.ConnectionTreeModel;
        object fileName = service.ConnectionFileName;
        string filePathSetting = OptionsConnectionsPage.Default.ConnectionFilePath;
        bool customLocation = OptionsBackupPage.Default.LoadConsFromCustomLocation;
        string backupLocation = OptionsBackupPage.Default.BackupLocation;
        string directory = Path.Combine(Path.GetTempPath(), "huherko-auto-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string file = Path.Combine(directory, "confCons.xml");
            RootNodeInfo root = new(RootNodeType.Connection);
            root.AddChild(new ConnectionInfo { Name = "before" });
            ConnectionTreeModel saved = new();
            saved.AddRootNode(root);
            new XmlConnectionsSaver(file, new SaveFilter()).Save(saved);
            UnsavedConnectionChanges changes = new(service);

            // As an import, so that the PuTTY sessions of the machine stay out of the tree.
            service.LoadConnections(false, true, file);
            Assert.That(changes.Exist, Is.False);

            ConnectionInfo connection = service.ConnectionTreeModel.GetRecursiveChildList().Single();
            connection.Name = "after";
            Assert.That(changes.Exist, Is.True);

            service.SaveConnections();
            Assert.That(changes.Exist, Is.False);

            connection.RemoveParent();
            Assert.That(changes.Exist, Is.True);

            service.LoadConnections(false, true, file);
            Assert.That(changes.Exist, Is.False);
        }
        finally
        {
            service.IsConnectionsFileLoaded = wasLoaded;
            typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionTreeModel))!.SetValue(service, model);
            typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionFileName))!.SetValue(service, fileName);
            OptionsConnectionsPage.Default.ConnectionFilePath = filePathSetting;
            OptionsBackupPage.Default.LoadConsFromCustomLocation = customLocation;
            OptionsBackupPage.Default.BackupLocation = backupLocation;
            Directory.Delete(directory, true);
        }
    }
}
