using System.Linq;
using System.Threading;
using HuherkoRemote.Config;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.UI.Controls;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

// "Connect" on a folder opens the connections in its subfolders, so "Disconnect" has to end them too.
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class ConnectionContextMenuDisconnectTests
{
    private int _confirmClose;
    private HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree _tree;
    private ConnectionContextMenu _menu;
    private ContainerInfo _folder;
    private ContainerInfo _subfolder;

    [SetUp]
    public void Setup()
    {
        _confirmClose = Settings.Default.ConfirmCloseConnection;
        Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.Never;
        _tree = new HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree();
        _menu = new ConnectionContextMenu(_tree);
        _folder = new ContainerInfo { Name = "folder" };
        _subfolder = new ContainerInfo { Name = "subfolder" };
        _folder.AddChild(_subfolder);
    }

    [TearDown]
    public void Teardown()
    {
        Settings.Default.ConfirmCloseConnection = _confirmClose;
        _menu.Dispose();
        _tree.Dispose();
    }

    [Test]
    public void SessionsInSubfoldersAreEnded()
    {
        ProtocolBase inFolder = Open(_folder);
        ProtocolBase inSubfolder = Open(_subfolder);

        _menu.DisconnectConnection(_folder);

        inFolder.Received(1).Disconnect();
        inSubfolder.Received(1).Disconnect();
    }

    [Test]
    public void EverySessionOfAConnectionIsEndedWhenEachLeavesTheListAtOnce()
    {
        ConnectionInfo connection = new();
        ProtocolBase[] sessions = [Substitute.For<ProtocolBase>(), Substitute.For<ProtocolBase>(), Substitute.For<ProtocolBase>()];
        foreach (ProtocolBase session in sessions)
        {
            connection.OpenConnections.Add(session);
            session.When(ending => ending.Disconnect()).Do(_ => connection.OpenConnections.Remove(session));
        }

        _menu.DisconnectConnection(connection);

        Assert.That(connection.OpenConnections.Count, Is.Zero);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TheMenuItemIsAvailableWhenASubfolderHasASession(bool open)
    {
        if (open) Open(_subfolder);

        _menu.ShowHideMenuItemsForContainer(_folder);

        Assert.That(_menu.Items.Find("_cMenTreeDisconnect", true).Single().Enabled, Is.EqualTo(open));
    }

    private static ProtocolBase Open(ContainerInfo folder)
    {
        ConnectionInfo connection = new();
        ProtocolBase session = Substitute.For<ProtocolBase>();
        connection.OpenConnections.Add(session);
        folder.AddChild(connection);
        return session;
    }
}
