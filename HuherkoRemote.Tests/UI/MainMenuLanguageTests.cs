using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.UI.Menu;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI;

// After the language is changed in the options, every item has the text it would have had from the start.
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class MainMenuLanguageTests
{
    private CultureInfo _culture;

    [SetUp]
    public void Setup() => _culture = Language.Culture;

    [TearDown]
    public void Teardown() => Language.Culture = _culture;

    [Test]
    public void TheFileMenuIsTranslated() => AssertTranslated(() => new FileMenu(), menu => menu.ApplyLanguage());

    [Test]
    public void TheViewMenuIsTranslated() => AssertTranslated(() => new ViewMenu(), menu => menu.ApplyLanguage());

    [Test]
    public void TheSessionsMenuIsTranslated() => AssertTranslated(() => new SessionsMenu(), menu => menu.ApplyLanguage());

    [Test]
    public void TheToolsMenuIsTranslated() => AssertTranslated(() => new ToolsMenu(), menu => menu.ApplyLanguage());

    [Test]
    public void TheHelpMenuIsTranslated() => AssertTranslated(() => new HelpMenu(), menu => menu.ApplyLanguage());

    private static void AssertTranslated<T>(Func<T> create, Action<T> applyLanguage) where T : ToolStripMenuItem
    {
        Language.Culture = CultureInfo.GetCultureInfo("en");
        using T changed = create();
        string[] english = Texts(changed);
        Language.Culture = CultureInfo.GetCultureInfo("pl");
        using T polish = create();
        // Adds the items of plugins that an earlier test may have loaded, as below.
        applyLanguage(polish);

        applyLanguage(changed);

        Assert.That(Texts(changed), Is.EqualTo(Texts(polish)));
        Assert.That(Texts(changed), Is.Not.EqualTo(english), "The menu is not translated at all.");
    }

    private static string[] Texts(ToolStripMenuItem menu) =>
        menu.DropDownItems.OfType<ToolStripMenuItem>().SelectMany(Texts).Prepend($"{menu.Name}: {menu.Text}").ToArray();
}
