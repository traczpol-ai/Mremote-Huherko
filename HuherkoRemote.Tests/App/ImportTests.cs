using System.IO;
using HuherkoRemote.App;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Tests.Properties;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

public class ImportTests
{
    [Test]
    public void ErrorHandlerCalledWhenUnsupportedFileExtensionFound()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".blah"))
        {
            var conService = new ConnectionsService(PuttySessionsManager.Instance);
            var container = new ContainerInfo();
            var exceptionOccurred = false;

            Import.HeadlessFileImport(new[] { file }, container, conService, s => exceptionOccurred = true);

            Assert.That(exceptionOccurred);
        }
    }

    [Test]
    public void AnErrorInOneFileDoNotPreventOtherFilesFromProcessing()
    {
        using (FileTestHelpers.DisposableTempFile(out var badFile, ".blah"))
        using (FileTestHelpers.DisposableTempFile(out var rdpFile, ".rdp"))
        {
            File.AppendAllText(rdpFile, Properties.Resources.test_remotedesktopconnection_rdp);
            var conService = new ConnectionsService(PuttySessionsManager.Instance);
            var container = new ContainerInfo();
            var exceptionCount = 0;

            Import.HeadlessFileImport(new[] { badFile, rdpFile }, container, conService, s => exceptionCount++);

            Assert.That(exceptionCount, Is.EqualTo(1));
            Assert.That(container.Children, Has.One.Items);
        }
    }

    // While no file counts as loaded, saving does nothing: every later edit would be lost.
    [Test]
    public void AFailedXmlImportLeavesTheLoadedFileSaveable()
    {
        bool wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        using (FileTestHelpers.DisposableTempFile(out var file, ".xml"))
        {
            try
            {
                File.WriteAllText(file, "<?xml version=\"1.0\" encoding=\"utf-8\"?><Connections ConfVersion=\"2.9\"><Node");
                Runtime.ConnectionsService.IsConnectionsFileLoaded = true;
                var container = new ContainerInfo();
                var failed = 0;

                Import.HeadlessFileImport(new[] { file }, container, new ConnectionsService(PuttySessionsManager.Instance), _ => failed++);

                Assert.That(failed, Is.EqualTo(1));
                Assert.That(container.Children, Is.Empty);
                Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.True);
            }
            finally
            {
                Runtime.ConnectionsService.IsConnectionsFileLoaded = wasLoaded;
            }
        }
    }
}