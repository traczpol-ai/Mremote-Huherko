using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Plugins;
using HuherkoRemote.Properties;
using HuherkoRemote.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms.OptionsPages;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class OptionsPluginsPageTests
{
    private Form _form;
    private PluginsPage _page;

    [SetUp]
    public void Setup()
    {
        _page = new PluginsPage { Dock = DockStyle.Fill };
        _page.ApplyLanguage();
        _page.LoadSettings();
        _page.ShowPluginEntries(
        [
            new PluginCatalogEntry("sample.enabled", "Enabled plugin", "1.0", true),
            new PluginCatalogEntry("sample.disabled", "Disabled plugin", "1.0", false)
        ]);
        _form = new Form { ClientSize = new System.Drawing.Size(830, 700) };
    }

    [TearDown]
    public void Teardown()
    {
        _form.Dispose();
        _page.Dispose();
    }

    [Test]
    public void TheHeaderDoesNotCoverThePluginList()
    {
        ShowPage();

        Control header = _page.Controls.Cast<Control>().Single(control => control is Panel);

        Assert.That(List.HeaderStyle, Is.Not.EqualTo(ColumnHeaderStyle.None));
        Assert.That(List.Top, Is.GreaterThanOrEqualTo(header.Bottom));
        Assert.That(List.Bottom, Is.EqualTo(_page.ClientSize.Height));
    }

    [Test]
    public void ShowingThePageIsNotAChange()
    {
        ShowPage();

        Assert.That(List.Items.Cast<ListViewItem>().Select(item => item.Checked), Is.EqualTo(new[] { true, false }));
        Assert.That(_page.HasChanges, Is.False);
    }

    [Test]
    public void SelectingAPluginThatHasItsOwnPanelIsNotAChange()
    {
        string originalAssignments = Settings.Default.PluginPanelAssignments;
        try
        {
            Settings.Default.PluginPanelAssignments = "sample.disabled=Tools";
            ShowPage();

            List.Items[1].Selected = true;

            Assert.That(PanelBox.Text, Is.EqualTo("Tools"));
            Assert.That(_page.HasChanges, Is.False);
            Assert.That(Settings.Default.PluginPanelAssignments, Is.EqualTo("sample.disabled=Tools"));
        }
        finally
        {
            Settings.Default.PluginPanelAssignments = originalAssignments;
        }
    }

    [Test]
    public void TurningAPluginOffAndOnAgainIsAChangeOnlyWhileItIsOff()
    {
        ShowPage();

        List.Items[0].Checked = false;
        Assert.That(_page.HasChanges, Is.True);

        List.Items[0].Checked = true;
        Assert.That(_page.HasChanges, Is.False);
    }

    private TextBox PanelBox => Descendants(_page).OfType<TextBox>().Single(box => !box.Text.Contains('\\'));

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(control => Descendants(control).Prepend(control));

    private ListView List => _page.Controls.OfType<ListView>().Single();

    private void ShowPage()
    {
        _form.Controls.Add(_page);
        _form.Show();
    }
}
