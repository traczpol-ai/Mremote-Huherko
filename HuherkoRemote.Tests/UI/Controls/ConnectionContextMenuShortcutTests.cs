using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI.Controls;
using HuherkoRemote.UI.Menu;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

// The shortcuts that keyboard_shortcuts.rst lists for the connection tree and the file menu.
[Apartment(ApartmentState.STA)]
public class ConnectionContextMenuShortcutTests
{
    private HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree _tree;
    private ConnectionContextMenu _menu;

    [SetUp]
    public void Setup()
    {
        _tree = new HuherkoRemote.UI.Controls.ConnectionTree.ConnectionTree();
        _menu = new ConnectionContextMenu(_tree);
    }

    [TearDown]
    public void Teardown()
    {
        _menu.Dispose();
        _tree.Dispose();
    }

    [TestCase("_cMenTreeAddConnection", Keys.Control | Keys.N)]
    [TestCase("_cMenTreeAddFolder", Keys.Control | Keys.Shift | Keys.N)]
    [TestCase("_cMenTreeConnect", Keys.Control | Keys.Shift | Keys.C)]
    [TestCase("_cMenTreeDuplicate", Keys.Control | Keys.D)]
    [TestCase("_cMenTreeRename", Keys.F2)]
    [TestCase("_cMenTreeDelete", Keys.Delete)]
    [TestCase("_cMenTreeMoveUp", Keys.Control | Keys.Up)]
    [TestCase("_cMenTreeMoveDown", Keys.Control | Keys.Down)]
    public void TheTreeHasTheShortcutExceptWhileANameIsEdited(string itemName, Keys shortcut)
    {
        ToolStripMenuItem item = (ToolStripMenuItem)_menu.Items.Find(itemName, true).Single();
        Assert.That(item.ShortcutKeys, Is.EqualTo(shortcut));

        _menu.DisableShortcutKeys();
        Assert.That(item.ShortcutKeys, Is.EqualTo(Keys.None));

        _menu.EnableShortcutKeys();
        Assert.That(item.ShortcutKeys, Is.EqualTo(shortcut));
    }

    [TestCase("mMenFileLoad", Keys.Control | Keys.O)]
    [TestCase("mMenFileSave", Keys.Control | Keys.S)]
    [TestCase("mMenFileSaveAs", Keys.Control | Keys.Shift | Keys.S)]
    public void TheFileMenuHasTheShortcut(string itemName, Keys shortcut)
    {
        using FileMenu menu = new();

        Assert.That(((ToolStripMenuItem)menu.DropDownItems.Find(itemName, true).Single()).ShortcutKeys, Is.EqualTo(shortcut));
    }
}
