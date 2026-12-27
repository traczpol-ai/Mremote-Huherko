using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI.Tabs;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Tabs;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class TerminalTitleOnTabTests
{
    [TestCase("root@web: /var/log", "web - root@web: /var/log")]
    [TestCase("  top  ", "web - top")]
    [TestCase("a & b", "web - a && b")]
    [TestCase("", "web")]
    [TestCase(null, "web")]
    [TestCase("192.0.2.1 - PuTTY", "web")]
    [TestCase("192.0.2.1 - PuTTYNG", "web")]
    [TestCase("PuTTY (inactive)", "web")]
    [TestCase("editing notes about PuTTY", "web - editing notes about PuTTY")]
    public void TheTitleFollowsTheNameOfTheTab(string title, string expected)
    {
        Assert.That(TerminalTitleOnTab.Compose("web", title), Is.EqualTo(expected));
    }

    // The server chooses the title
    [Test]
    public void CharactersThatDisturbTheTabAreLeftOut()
    {
        Assert.That(TerminalTitleOnTab.Compose("web", "a\r\nb\u202Ec\u2066d"), Is.EqualTo("web - abcd"));
    }

    [Test]
    public void ALongTitleIsCut()
    {
        Assert.That(TerminalTitleOnTab.Compose("web", new string('x', 5000)), Is.EqualTo("web - " + new string('x', 100) + "…"));
    }

    [Test]
    public void TheTabFollowsTheTitleOfTheWindow()
    {
        using var terminal = new Form { Text = "first" };
        using var tab = new ConnectionTab { TabText = "web" };
        using var title = new TerminalTitleOnTab(tab, terminal.Handle);

        title.Refresh();
        Assert.That(tab.TabText, Is.EqualTo("web - first"));

        terminal.Text = "second";
        title.Refresh();
        Assert.That(tab.TabText, Is.EqualTo("web - second"));

        terminal.Text = "";
        title.Refresh();
        Assert.That(tab.TabText, Is.EqualTo("web"));
    }

    [Test]
    public void ANameThatTheUserGaveStays()
    {
        using var terminal = new Form { Text = "first" };
        using var tab = new ConnectionTab { TabText = "web" };
        using var title = new TerminalTitleOnTab(tab, terminal.Handle);
        title.Refresh();

        tab.TabText = "mine";
        terminal.Text = "second";
        title.Refresh();

        Assert.That(tab.TabText, Is.EqualTo("mine"));
    }

    [Test]
    public void AClosedTabIsNoProblem()
    {
        using var terminal = new Form { Text = "first" };
        var tab = new ConnectionTab { TabText = "web" };
        using var title = new TerminalTitleOnTab(tab, terminal.Handle);
        tab.Dispose();

        Assert.DoesNotThrow(title.Refresh);
    }
}
