using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI.Controls.ModelList;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls.ModelList;

[Apartment(ApartmentState.STA)]
public class ModelTreeViewTests
{
    private const int WM_LBUTTONDOWN = 0x0201;

    private Form _form;
    private TestTree _tree;
    private Node _root;
    private Node _folder;
    private Node _other;

    [SetUp]
    public void SetUp()
    {
        _folder = new Node("folder", new Node("alpha"), new Node("beta"));
        _other = new Node("other", new Node("gamma"));
        _root = new Node("root", _folder, _other);
        _tree = new TestTree { Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.None };
        _tree.Columns.Add(new ModelListColumn { AspectName = nameof(Node.Name), Width = 300 });
        _tree.ChildrenGetter = model => ((Node)model).Children;
        _form = new Form { Width = 400, Height = 300, ShowInTaskbar = false };
        _form.Controls.Add(_tree);
        _form.Show();
        _tree.SetObjects([_root]);
    }

    [TearDown]
    public void TearDown() => _form.Dispose();

    private IEnumerable<string> Rows => _tree.FilteredObjects.Select(model => ((Node)model).Name);

    [Test]
    public void OnlyExpandedBranchesHaveRows()
    {
        Assert.That(Rows, Is.EqualTo(new[] { "root" }));

        _tree.Expand(_root);
        _tree.Expand(_other);

        Assert.That(Rows, Is.EqualTo(new[] { "root", "folder", "other", "gamma" }));
        Assert.That(_tree.VirtualListSize, Is.EqualTo(4));
        Assert.That(_tree.ModelToItem(_other.Children[0]).IndentCount, Is.EqualTo(3));
    }

    [Test]
    public void ACollapsedBranchRemembersWhatWasExpandedInIt()
    {
        _tree.ExpandAll();
        _tree.Collapse(_root);
        Assert.That(Rows, Is.EqualTo(new[] { "root" }));

        _tree.Expand(_root);

        Assert.That(Rows, Is.EqualTo(new[] { "root", "folder", "alpha", "beta", "other", "gamma" }));
    }

    [Test]
    public void AHandlerCanRefuseToExpandAndToCollapse()
    {
        _tree.Expanding += Refuse;
        _tree.Expand(_root);
        Assert.That(_tree.IsExpanded(_root), Is.False);

        _tree.Expanding -= Refuse;
        _tree.Expand(_root);
        _tree.Collapsing += Refuse;
        _tree.Collapse(_root);
        Assert.That(_tree.IsExpanded(_root), Is.True);

        static void Refuse(object sender, TreeBranchCancelEventArgs e) => e.Cancel = true;
    }

    [Test]
    public void AnObjectWithoutChildrenDoesNotExpand()
    {
        _tree.ExpandAll();
        bool raised = false;
        _tree.Expanded += (_, _) => raised = true;

        _tree.Expand(_folder.Children[0]);

        Assert.That(raised, Is.False);
        Assert.That(_tree.IsExpanded(_folder.Children[0]), Is.False);
    }

    [Test]
    public void TheSelectionStaysOnItsObjectsWhenRowsMove()
    {
        _tree.Expand(_root);
        _tree.Expand(_other);
        Node gamma = _other.Children[0];
        _tree.SelectObject(gamma, true);

        _tree.Expand(_folder);

        Assert.That(_tree.SelectedObject, Is.SameAs(gamma));
        Assert.That(_tree.SelectedIndex, Is.EqualTo(5));
        Assert.That(_tree.FocusedItem?.Index, Is.EqualTo(5));
    }

    [Test]
    public void ARemovedObjectIsNoLongerSelected()
    {
        _tree.ExpandAll();
        _tree.SelectedObject = _folder.Children[1];
        Application.DoEvents();
        int changes = 0;
        _tree.SelectedIndexChanged += (_, _) => changes++;

        _folder.Children.RemoveAt(1);
        _tree.RefreshObject(_folder);

        Assert.That(_tree.SelectedObject, Is.Null);
        Assert.That(_tree.SelectedIndices, Is.Empty);
        Assert.That(changes, Is.EqualTo(1));
    }

    [Test]
    public void SeveralRowsCanBeSelectedAndThenNoSingleObjectIs()
    {
        _tree.ExpandAll();

        _tree.SelectAll();

        Assert.That(_tree.SelectedObjects, Has.Count.EqualTo(6));
        Assert.That(_tree.SelectedObject, Is.Null);
        Assert.That(_tree.SelectedItem, Is.Null);
    }

    [Test]
    public void SelectionChangedIsRaisedOnceForManyChanges()
    {
        _tree.ExpandAll();
        Application.DoEvents();
        int changes = 0;
        _tree.SelectionChanged += (_, _) => changes++;

        foreach (object model in _tree.FilteredObjects.ToList())
            _tree.SelectedObject = model;
        Assert.That(changes, Is.Zero);
        // The program is idle when its message loop has nothing to do.
        Application.RaiseIdle(EventArgs.Empty);

        Assert.That(changes, Is.EqualTo(1));
    }

    [Test]
    public void TheFilterShowsMatchesAndTheWayToThem()
    {
        _tree.ExpandAll();
        _tree.UseFiltering = true;

        _tree.ModelFilter = new NameFilter("beta");
        Assert.That(Rows, Is.EqualTo(new[] { "root", "folder", "beta" }));

        // The folder stays, because the match is still in it.
        _tree.Collapse(_folder);
        Assert.That(Rows, Is.EqualTo(new[] { "root", "folder" }));

        _tree.UseFiltering = false;
        Assert.That(Rows, Is.EqualTo(new[] { "root", "folder", "other", "gamma" }));
    }

    [Test]
    public void TheArrowKeysMoveThroughTheBranches()
    {
        _tree.SelectObject(_root, true);

        _tree.Press(Keys.Right);
        Assert.That(_tree.IsExpanded(_root), Is.True);
        Assert.That(_tree.SelectedObject, Is.SameAs(_root));

        _tree.Press(Keys.Right);
        Assert.That(_tree.SelectedObject, Is.SameAs(_folder));

        _tree.Press(Keys.Left);
        Assert.That(_tree.SelectedObject, Is.SameAs(_root));

        _tree.Press(Keys.Left);
        Assert.That(_tree.IsExpanded(_root), Is.False);
    }

    [Test]
    public void AClickOnTheSignExpandsWithoutSelecting()
    {
        _tree.Expand(_root);
        Rectangle row = _tree.GetItemRect(1);
        int sign = row.Left + ModelTreeView.PixelsPerLevel + ModelTreeView.PixelsPerLevel / 2;

        Click(sign, row.Top + row.Height / 2);

        Assert.That(_tree.IsExpanded(_folder), Is.True);
        Assert.That(_tree.SelectedObjects, Is.Empty);
    }

    [Test]
    public void TypingFindsTheNextRowAndStartsAgainAtTheTop()
    {
        _tree.ExpandAll();

        Assert.That(_tree.FindRow("G", 0), Is.EqualTo(5));
        Assert.That(_tree.FindRow("fol", 4), Is.EqualTo(1));
        Assert.That(_tree.FindRow("nothing", 0), Is.EqualTo(-1));
    }

    [Test]
    public void TheEdgesOfARowAreThePlacesBetweenRows()
    {
        _tree.ExpandAll();
        Rectangle row = _tree.GetItemRect(2);

        Assert.Multiple(() =>
        {
            Assert.That(_tree.FindDropTarget(new Point(80, row.Top + 1)), Is.EqualTo((2, DropTargetLocation.AboveItem)));
            Assert.That(_tree.FindDropTarget(new Point(80, row.Top + row.Height / 2)), Is.EqualTo((2, DropTargetLocation.Item)));
            Assert.That(_tree.FindDropTarget(new Point(80, row.Bottom - 1)), Is.EqualTo((2, DropTargetLocation.BelowItem)));
            Assert.That(_tree.FindDropTarget(new Point(80, _tree.GetItemRect(5).Bottom + 1)), Is.EqualTo((5, DropTargetLocation.BelowItem)));
            Assert.That(_tree.FindDropTarget(new Point(80, _tree.GetItemRect(5).Bottom + 50)).Location, Is.EqualTo(DropTargetLocation.None));
        });
    }

    [Test]
    public void ACellHasTheColorOfTheHandlerAndTheNameOfTheSelection()
    {
        _tree.ExpandAll();
        _tree.BackColor = Color.White;
        _tree.UnfocusedSelectedBackColor = Color.Lime;
        _tree.SelectedBackColor = Color.Lime;
        _tree.HideSelection = false;
        _tree.FormatCell += (_, e) => e.SubItem.BackColor = e.Model == _other ? Color.Red : Color.Empty;
        _tree.SelectedObject = _folder;
        _tree.RefreshObject(_other);

        using Bitmap picture = new(_tree.Width, _tree.Height);
        _tree.DrawToBitmap(picture, new Rectangle(Point.Empty, _tree.Size));

        Rectangle other = _tree.GetItemRect(4);
        Rectangle selected = _tree.GetItemRect(1);
        List<int> selectedColors = Enumerable.Range(0, 299).Select(x => picture.GetPixel(x, selected.Top + selected.Height / 2).ToArgb()).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(picture.GetPixel(250, other.Top + 5).ToArgb(), Is.EqualTo(Color.Red.ToArgb()));
            // Without FullRowSelect, only the name is marked.
            Assert.That(selectedColors, Does.Contain(Color.Lime.ToArgb()));
            Assert.That(selectedColors[250], Is.EqualTo(Color.White.ToArgb()));
        });
    }

    [Test]
    public void ToolTipsComeFromTheHandler()
    {
        Assert.That(_tree.GetCellToolTip(_root, null), Is.Null);

        _tree.CellToolTipShowing += (_, e) => e.Text = "about " + ((Node)e.Model).Name;

        Assert.That(_tree.GetCellToolTip(_root, null), Is.EqualTo("about root"));
    }

    [Test]
    public void ThousandsOfRowsAreShownQuickly()
    {
        Node large = new("large", Enumerable.Range(0, 200)
            .Select(folder => new Node($"folder {folder}", Enumerable.Range(0, 50).Select(i => new Node($"server {folder}-{i}")).ToArray()))
            .ToArray());
        _tree.SetObjects([large]);
        Stopwatch watch = Stopwatch.StartNew();

        _tree.ExpandAll();
        _tree.SelectedObject = large.Children[199].Children[49];
        _tree.EnsureModelVisible(large.Children[199].Children[49]);
        for (int i = 0; i < 50; i++)
            _tree.RefreshObject(large.Children[i]);
        _tree.Update();

        Assert.That(_tree.GetItemCount(), Is.EqualTo(1 + 200 + 10000));
        Assert.That(_tree.SelectedIndex, Is.EqualTo(10200));
        // Far more than needed, so that a slow build server does not matter.
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
    }

    private void Click(int x, int y) => SendMessage(_tree.Handle, WM_LBUTTONDOWN, 1, (nint)((y << 16) | x));

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private sealed class Node(string name, params Node[] children)
    {
        public string Name { get; set; } = name;
        public List<Node> Children { get; } = [.. children];
    }

    private sealed class NameFilter(string name) : IModelFilter
    {
        public bool Filter(object modelObject) => ((Node)modelObject).Name == name;
    }

    private sealed class TestTree : ModelTreeView
    {
        public void Press(Keys key) => OnKeyDown(new KeyEventArgs(key));
    }
}
