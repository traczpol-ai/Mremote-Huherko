using System.Threading;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

[Apartment(ApartmentState.STA)]
public class ConnectionTreeSelectionTests
{
    private HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree _tree;
    private ConnectionInfo _web;
    private ConnectionInfo _windows;

    [SetUp]
    public void SetUp()
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        ContainerInfo folder = new() { Name = "folder" };
        _web = new ConnectionInfo { Name = "web" };
        _windows = new ConnectionInfo { Name = "windows" };
        root.AddChild(folder);
        folder.AddChildRange(new[] { _web, _windows });
        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        _tree = new HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree { ConnectionTreeModel = model };
        _tree.ExpandAll();
    }

    [TearDown]
    public void TearDown() => _tree.Dispose();

    [Test]
    public void TheFilterSelectsTheFirstMatchWhenItHidesTheSelection()
    {
        _tree.SelectedObject = _web;

        _tree.ApplyFilter("win");

        Assert.That(_tree.SelectedNode, Is.SameAs(_windows));
    }

    [Test]
    public void TheFilterKeepsASelectionThatIsStillShown()
    {
        _tree.SelectedObject = _windows;

        _tree.ApplyFilter("w");

        Assert.That(_tree.SelectedNode, Is.SameAs(_windows));
    }
}
