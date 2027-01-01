using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Controls.ModelList;
using HuherkoRemote.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;
using WeifenLuo.WinFormsUI.ThemeVS2015;

namespace HuherkoRemote.Tests.UI.Window;

[Apartment(ApartmentState.STA)]
public class ConnectionSearchWindowTests
{
    private ConnectionTreeModel _model;
    private ContainerInfo _oslo;
    private ConnectionInfo _web;
    private ConnectionInfo _database;

    [SetUp]
    public void SetUp()
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        _oslo = new ContainerInfo { Name = "Oslo" };
        ContainerInfo test = new() { Name = "Test" };
        _web = new ConnectionInfo { Name = "Web01", Hostname = "10.0.0.1", Protocol = ProtocolType.SSH2 };
        _database = new ConnectionInfo
        {
            Name = "db", Hostname = "db.example", Protocol = ProtocolType.RDP, Description = "orders, hunter2",
            Username = "alice", Password = "secretword", UserField = "fieldword"
        };
        root.AddChild(_oslo);
        _oslo.AddChild(test);
        test.AddChild(_web);
        _oslo.AddChild(_database);
        _model = new ConnectionTreeModel();
        _model.AddRootNode(root);
    }

    [TestCase("web", "Web01")]
    [TestCase("10.0", "Web01")]
    [TestCase("ORDERS", "db")]
    [TestCase("oslo", "Web01,db")]
    [TestCase("  test   web ", "Web01")]
    [TestCase("oslo nothing", "")]
    [TestCase(" ", "")]
    [TestCase("alice", "", Description = "A login")]
    [TestCase("secretword", "", Description = "A password")]
    [TestCase("fieldword", "", Description = "The user field")]
    public void EveryWordMustMatch(string text, string expected)
    {
        Assert.That(string.Join(',', ConnectionSearch.Find(_model, text).Select(result => result.Name)), Is.EqualTo(expected));
    }

    [Test]
    public void TheResultsShowNothingThatCanBeSecret()
    {
        using ConnectionSearchWindow window = NewWindow(out _, out _);
        using Form form = Show(window);
        window.SearchText.Text = "orders";
        window.Search();

        ListView list = window.Controls.OfType<ListView>().Single();
        Assert.That(list.Items.Cast<ListViewItem>().SelectMany(item => item.SubItems.Cast<ListViewItem.ListViewSubItem>()).Select(cell => cell.Text),
                    Is.EqualTo(new[] { "db", "Oslo", "db.example", "RDP" }));
        Assert.That(window.Results.Single().Folder, Is.EqualTo("Oslo"));
        Assert.That(ConnectionSearch.Find(_model, "web").Single().Folder, Is.EqualTo("Oslo / Test"));
    }

    [Test]
    public void TheSelectedResultOpensUnlessItWasDeleted()
    {
        using ConnectionSearchWindow window = NewWindow(out List<ConnectionInfo> opened, out List<ConnectionInfo> shown);
        using Form form = Show(window);
        window.SearchText.Text = "web";
        // Before the delay is over
        Press(window.SearchText, Keys.Enter);
        Assert.That(opened, Is.EqualTo(new[] { _web }));
        Assert.That(shown, Is.Empty);

        _web.RemoveParent();
        Press(window.SearchText, Keys.Enter);
        Assert.That(opened, Has.Count.EqualTo(1));
    }

    [Test]
    public void TheResultsFollowTheList()
    {
        using ConnectionSearchWindow window = NewWindow(out _, out _);
        using Form form = Show(window);
        window.SearchText.Text = "oslo";
        window.Search();
        ModelListViewBase list = window.Controls.OfType<ModelListViewBase>().Single();
        list.SelectedIndex = 1;

        _web.Name = "renamed";
        _oslo.AddChild(new ConnectionInfo { Name = "new" });
        for (int i = 0; i < 100 && window.Results.Count < 3; i++)
        {
            Thread.Sleep(20);
            Application.DoEvents();
        }

        Assert.That(window.Results.Select(result => result.Name), Is.EqualTo(new[] { "renamed", "db", "new" }));
        Assert.That(((ConnectionSearch.Result)list.SelectedObject).Connection, Is.SameAs(_database));
    }

    [Test]
    public void OnlyTheFirstOfManyAreShown()
    {
        for (int i = 0; i < ConnectionSearchWindow.MostResults; i++) _oslo.AddChild(new ConnectionInfo { Name = "many" });
        using ConnectionSearchWindow window = NewWindow(out _, out _);
        using Form form = Show(window);
        window.SearchText.Text = "oslo";
        window.Search();

        Assert.That(window.Results, Has.Count.EqualTo(ConnectionSearchWindow.MostResults));
        Assert.That(window.Count.Text, Is.EqualTo(string.Format(Language.ConnectionSearchTooMany, ConnectionSearchWindow.MostResults, ConnectionSearchWindow.MostResults + 2)));
    }

    [Test]
    public void AClosedWindowComesBackWhereItWas()
    {
        using ConnectionSearchWindow window = NewWindow(out _, out _);
        using Form form = Show(window);
        window.Show(window.DockPanel, DockState.DockRight);
        // The button in the title
        window.Pane.CloseActiveContent();
        Assert.That(window.IsHidden, Is.True);

        window.ShowIn(window.DockPanel);

        Assert.That(window.DockState, Is.EqualTo(DockState.DockRight));
    }

    private ConnectionSearchWindow NewWindow(out List<ConnectionInfo> opened, out List<ConnectionInfo> shown)
    {
        ConnectionsService service = new(PuttySessionsManager.Instance);
        typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionTreeModel))!.SetValue(service, _model);
        List<ConnectionInfo> openedNow = opened = [];
        List<ConnectionInfo> shownNow = shown = [];
        return new ConnectionSearchWindow(service, openedNow.Add, shownNow.Add);
    }

    private static Form Show(ConnectionSearchWindow window)
    {
        Form form = new() { Width = 800, Height = 600, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000) };
        DockPanel dockPanel = new() { Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow, Theme = new VS2015LightTheme() };
        form.Controls.Add(dockPanel);
        form.Show();
        window.ShowIn(dockPanel);
        return form;
    }

    private static void Press(Control control, Keys key) =>
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(control, [new KeyEventArgs(key)]);
}
