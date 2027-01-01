using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins;
using HuherkoRemote.UI.Controls;
using HuherkoRemote.UI.Window;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

[Apartment(ApartmentState.STA)]
public class ConnectionContextMenuBrowseFilesTests
{
    private HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree _tree;
    private ConnectionContextMenu _menu;
    private ToolStripItem _item;
    private PluginService _plugins;

    [SetUp]
    public void Setup()
    {
        _tree = new HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree();
        _menu = new ConnectionContextMenu(_tree);
        _item = _menu.Items.Cast<ToolStripItem>().Single(item => item.Name == "_cMenTreeBrowseFiles");
        IToolWindowPlugin plugin = Substitute.For<IToolWindowPlugin>();
        plugin.Id.Returns(ConnectionWindow.SftpBrowserPluginId);
        _plugins = new PluginService([plugin]);
    }

    [TearDown]
    public void Teardown()
    {
        _menu.Dispose();
        _tree.Dispose();
    }

    [TestCase(ProtocolType.SSH2, true)]
    [TestCase(ProtocolType.RDP, false)]
    public void OnlyAnSshConnectionHasTheCommand(ProtocolType protocol, bool expected)
    {
        _menu.ShowHideBrowseFiles(new ConnectionInfo { Protocol = protocol }, _plugins);

        Assert.That(_item.Available, Is.EqualTo(expected));
        Assert.That(_item.Enabled, Is.True);
    }

    [Test]
    public void AFolderDoesNotHaveTheCommand()
    {
        _menu.ShowHideBrowseFiles(new ContainerInfo { Protocol = ProtocolType.SSH2 }, _plugins);

        Assert.That(_item.Available, Is.False);
    }

    [Test]
    public void WithoutThePluginThereIsNoCommand()
    {
        _menu.ShowHideBrowseFiles(new ConnectionInfo { Protocol = ProtocolType.SSH2 }, new PluginService());

        Assert.That(_item.Available, Is.False);
    }

    // The files would be read from another server, or from none, if the tunnel were left out.
    [Test]
    public void AConnectionThroughATunnelHasToBeOpenedFirst()
    {
        _menu.ShowHideBrowseFiles(new ConnectionInfo { Protocol = ProtocolType.SSH2, SSHTunnelConnectionName = "gate" }, _plugins);

        Assert.That(_item.Available, Is.True);
        Assert.That(_item.Enabled, Is.False);
        Assert.That(_item.ToolTipText, Is.Not.Empty);
    }
}
