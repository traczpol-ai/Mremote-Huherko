using System.Linq;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.Plugins;
using mRemoteNG.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace mRemoteNGTests.UI.Forms.OptionsPages;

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

    private ListView List => _page.Controls.OfType<ListView>().Single();

    private void ShowPage()
    {
        _form.Controls.Add(_page);
        _form.Show();
    }
}
