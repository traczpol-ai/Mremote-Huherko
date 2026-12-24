using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI.Controls.ModelList;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls.ModelList;

[Apartment(ApartmentState.STA)]
public class ModelListViewTests
{
    private const int WM_LBUTTONDOWN = 0x0201;

    private Form _form;
    private TestList _list;
    private ModelListColumn _name;
    private ModelListColumn _kind;
    private ModelListColumn _active;

    [SetUp]
    public void SetUp()
    {
        _name = new ModelListColumn { AspectName = nameof(Tool.Name), Text = "Name", Width = 100 };
        _kind = new ModelListColumn { AspectName = nameof(Tool.Kind), Text = "Kind", Width = 100 };
        _active = new ModelListColumn { AspectName = nameof(Tool.Active), Text = "Active", Width = 60, CheckBoxes = true, Groupable = false };
        _list = new TestList
        {
            Dock = DockStyle.Fill, ShowGroups = false, FullRowSelect = true, HideSelection = false,
            CellEditing = true, UseNotifyPropertyChanged = true
        };
        _list.AllColumns.AddRange([_name, _kind, _active]);
        _list.Columns.AddRange([_name, _kind, _active]);
        _form = new Form { Width = 400, Height = 300, ShowInTaskbar = false };
        _form.Controls.Add(_list);
        _form.Show();
    }

    [TearDown]
    public void TearDown() => _form.Dispose();

    private string[] Names => _list.Items.Cast<ListViewItem>().Select(item => item.Text).ToArray();

    [Test]
    public void RowsKeepTheOrderOfTheObjectsUntilTheUserSorts()
    {
        _list.SetObjects(new[] { new Tool("b", "x"), new Tool("a", "y"), new Tool("C", "x") });
        Assert.That(Names, Is.EqualTo(new[] { "b", "a", "C" }));

        _list.ClickColumn(0);
        Assert.That(Names, Is.EqualTo(new[] { "a", "b", "C" }));

        _list.ClickColumn(0);
        Assert.That(Names, Is.EqualTo(new[] { "C", "b", "a" }));

        // Rows with the same value follow the first column.
        _list.ClickColumn(1);
        Assert.That(Names, Is.EqualTo(new[] { "b", "C", "a" }));

        _list.Unsort();
        Assert.That(Names, Is.EqualTo(new[] { "b", "a", "C" }));
    }

    [Test]
    public void AColumnThatCannotSortIsIgnored()
    {
        _name.Sortable = false;
        _list.SetObjects(new[] { new Tool("b", ""), new Tool("a", "") });

        _list.ClickColumn(0);

        Assert.That(Names, Is.EqualTo(new[] { "b", "a" }));
    }

    [Test]
    public void GroupsFollowTheirColumnAndRowsTheSortedOne()
    {
        _list.ShowGroups = true;
        _list.AlwaysGroupByColumn = _kind;
        _list.SetObjects(new[] { new Tool("b", "web"), new Tool("c", "admin"), new Tool("a", "web") });

        Assert.That(_list.Groups.Cast<ListViewGroup>().Select(group => group.Header), Is.EqualTo(new[] { "admin", "web" }));
        Assert.That(Names, Is.EqualTo(new[] { "c", "a", "b" }));

        // A check box cannot make groups, so the ones before stay.
        _list.AlwaysGroupByColumn = null;
        _list.ClickColumn(1);
        _list.ClickColumn(2);
        Assert.That(_list.Groups, Has.Count.EqualTo(2));
    }

    [Test]
    public void ACollapsedGroupStaysCollapsedWhenTheRowsAreMadeAnew()
    {
        _list.ShowGroups = true;
        _list.AlwaysGroupByColumn = _kind;
        Tool[] tools = [new("a", "web"), new("b", "admin")];
        _list.SetObjects(tools);
        _list.Groups[1].CollapsedState = ListViewGroupCollapsedState.Collapsed;

        _list.SetObjects(tools, true);

        Assert.That(_list.Groups[0].CollapsedState, Is.EqualTo(ListViewGroupCollapsedState.Expanded));
        Assert.That(_list.Groups[1].CollapsedState, Is.EqualTo(ListViewGroupCollapsedState.Collapsed));
    }

    [Test]
    public void TheSelectionStaysWhenTheObjectsAreSetAgain()
    {
        Tool[] tools = [new("a", ""), new("b", "")];
        _list.SetObjects(tools);
        _list.SelectedObject = tools[1];
        int changes = 0;
        _list.SelectedIndexChanged += (_, _) => changes++;

        _list.SetObjects(tools.Reverse(), true);

        Assert.That(_list.SelectedObject, Is.SameAs(tools[1]));
        Assert.That(_list.SelectedIndex, Is.Zero);
        Assert.That(changes, Is.Zero);
    }

    [Test]
    public void ARowFollowsItsObjectUntilTheListIsGone()
    {
        Tool tool = new("a", "");
        _list.SetObjects(new[] { tool });

        tool.Name = "new";
        Assert.That(Names, Is.EqualTo(new[] { "new" }));

        _list.Dispose();
        Assert.That(tool.HasSubscribers, Is.False);
    }

    [Test]
    public void AClickOnACheckBoxChangesTheObjectOnly()
    {
        Tool tool = new("a", "");
        _list.SetObjects(new[] { tool });
        Rectangle cell = _list.Items[0].SubItems[2].Bounds;

        Click(cell.Left + 6, cell.Top + cell.Height / 2);
        Assert.That(tool.Active, Is.True);
        Assert.That(_list.SelectedObjects, Is.Empty);

        _active.IsEditable = false;
        Click(cell.Left + 6, cell.Top + cell.Height / 2);
        Assert.That(tool.Active, Is.True);
    }

    [Test]
    public void F2EditsTheNameAndTabTheNextCell()
    {
        Tool tool = new("a", "kind");
        _list.SetObjects(new[] { tool });
        _list.SelectObject(tool, true);

        _list.Press(Keys.F2);
        TextBox editor = _list.Controls.OfType<TextBox>().Single();
        Assert.That(editor.Text, Is.EqualTo("a"));
        editor.Text = "b";
        _list.Press(Keys.Tab);
        Assert.That(tool.Name, Is.EqualTo("b"));

        _list.Controls.OfType<TextBox>().Single().Text = "forgotten";
        _list.Press(Keys.Escape);
        Assert.That(tool.Kind, Is.EqualTo("kind"));
        Assert.That(_list.IsCellEditing, Is.False);
        Assert.That(_list.Controls, Is.Empty);
    }

    [Test]
    public void WithoutCellEditingF2DoesNothing()
    {
        Tool tool = new("a", "");
        _list.CellEditing = false;
        _list.SetObjects(new[] { tool });
        _list.SelectObject(tool, true);

        _list.Press(Keys.F2);

        Assert.That(_list.IsCellEditing, Is.False);
    }

    [Test]
    public void TheMenuOfTheHeaderHidesAndShowsColumns()
    {
        _list.SetObjects(new[] { new Tool("a", "kind") });
        using ContextMenuStrip menu = _list.CreateHeaderMenu(1);
        Assert.That(menu.Items.Cast<ToolStripItem>().Select(item => item.Text), Is.EqualTo(new[] { "Name", "Kind", "Active" }));
        Assert.That(menu.Items[0].Enabled, Is.False, "the first column cannot be hidden");

        menu.Items[1].PerformClick();
        Assert.That(_list.Columns.Cast<ColumnHeader>(), Is.EqualTo(new[] { _name, _active }));
        Assert.That(_list.Items[0].SubItems, Has.Count.EqualTo(2));

        menu.Items[1].PerformClick();
        Assert.That(_list.Columns.Cast<ColumnHeader>(), Is.EqualTo(new[] { _name, _kind, _active }));
    }

    [Test]
    public void TheMenuOfTheHeaderSortsAndGroups()
    {
        _list.ShowCommandsInHeaderMenu = true;
        _list.SetObjects(new[] { new Tool("a", "web"), new Tool("b", "admin") });
        using ContextMenuStrip menu = _list.CreateHeaderMenu(1);

        Command(menu, "Sort descending by 'Kind'").PerformClick();
        Assert.That(Names, Is.EqualTo(new[] { "a", "b" }));

        Command(menu, "Group by 'Kind'").PerformClick();
        Assert.That(_list.Groups, Has.Count.EqualTo(2));

        using ContextMenuStrip grouped = _list.CreateHeaderMenu(1);
        Command(grouped, "Turn off groups").PerformClick();
        Assert.That(_list.Groups, Is.Empty);
    }

    [Test]
    public void GroupedCellsHaveLinesInTheirColor()
    {
        // The picture includes the border, the places of the cells do not.
        _list.BorderStyle = BorderStyle.None;
        _list.CellBorderColor = Color.Red;
        _list.HeaderBackColor = Color.Blue;
        _list.HeaderForeColor = Color.White;
        _list.ShowGroups = true;
        _list.AlwaysGroupByColumn = _kind;
        _list.SetObjects(new[] { new Tool("a", "web"), new Tool("b", "admin"), new Tool("c", "") });
        _list.Update();

        using Bitmap picture = new(_list.Width, _list.Height);
        _list.DrawToBitmap(picture, new Rectangle(Point.Empty, _list.Size));

        Rectangle cell = _list.Items[2].SubItems[1].Bounds;
        Assert.That(picture.GetPixel(cell.Left, cell.Top + 4).ToArgb(), Is.EqualTo(Color.Red.ToArgb()));
        Assert.That(picture.GetPixel(cell.Left + 10, cell.Top).ToArgb(), Is.EqualTo(Color.Red.ToArgb()));
    }

    [Test]
    public void AColumnCanFillTheFreeSpace()
    {
        _active.FillsFreeSpace = true;

        _form.Width += 50;

        Assert.That(_active.Width, Is.EqualTo(_list.ClientSize.Width - 200));
    }

    [Test]
    public void ARowCanBeHigherThanItsText()
    {
        _list.SetObjects(new[] { new Tool("a", "") });

        _list.RowHeight = 40;

        Assert.That(_list.GetItemRect(0).Height, Is.InRange(40, 42));
    }

    [Test]
    public void CopiedRowsAreTextCsvAndHtml()
    {
        string[][] rows = [["a \"b\"", "ż<1>"]];

        Assert.That(ModelListExport.ToText(rows), Is.EqualTo("a \"b\"\tż<1>\r\n"));
        Assert.That(ModelListExport.ToCsv(rows), Is.EqualTo("\"a \"\"b\"\"\",\"ż<1>\"\r\n"));

        byte[] html = Encoding.UTF8.GetBytes(ModelListExport.ToClipboardHtml(rows));
        string text = Encoding.UTF8.GetString(html);
        int Position(string name) => int.Parse(text.Substring(text.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1, 10));
        string fragment = Encoding.UTF8.GetString(html[Position("StartFragment")..Position("EndFragment")]);
        Assert.That(fragment, Does.StartWith("<table>").And.EndsWith("</table>").And.Contain("&lt;1&gt;"));
        Assert.That(Encoding.UTF8.GetString(html[Position("StartHTML")..Position("EndHTML")]), Does.StartWith("<html>").And.EndsWith("</html>"));
    }

    private static ToolStripItem Command(ToolStrip menu, string text) => menu.Items.Cast<ToolStripItem>().Single(item => item.Text == text);

    private void Click(int x, int y) => SendMessage(_list.Handle, WM_LBUTTONDOWN, 1, (nint)((y << 16) | x));

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private sealed class Tool(string name, string kind) : INotifyPropertyChanged
    {
        private string _name = name;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public string Kind { get; set; } = kind;
        public bool Active { get; set; }
        public bool HasSubscribers => PropertyChanged != null;
        public event PropertyChangedEventHandler PropertyChanged;
    }

    private sealed class TestList : ModelListView
    {
        public void ClickColumn(int index) => OnColumnClick(new ColumnClickEventArgs(index));
        public void Press(Keys keys) => ProcessDialogKey(keys);
    }
}
