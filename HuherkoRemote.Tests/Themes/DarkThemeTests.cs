using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls;
using HuherkoRemote.UI.Controls.ConnectionTree;
using HuherkoRemote.UI.Forms.OptionsPages;
using HuherkoRemote.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Tests.Themes;

[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class DarkThemeTests
{
    private ThemeInfo _originalTheme;

    [SetUp]
    public void Setup()
    {
        ThemeManager manager = ThemeManager.getInstance();
        _originalTheme = manager.ActiveTheme;
        manager.ActiveTheme = manager.getTheme("vs2015darkNG");
        Assert.That(manager.IsActiveThemeDark, Is.True);
    }

    [TearDown]
    public void Teardown() => ThemeManager.getInstance().ActiveTheme = _originalTheme;

    [Test]
    public void TheSelectedConnectionIsReadable()
    {
        using ConnectionTreeWindow window = new(new DockContent());
        ConnectionTree tree = window.ConnectionTree;

        Assert.Multiple(() =>
        {
            // White on the blue of the Visual Studio themes is 2.9:1; black on the dark blue of Windows was less.
            Assert.That(Contrast(tree.SelectedForeColor, tree.SelectedBackColor), Is.GreaterThan(2.8));
            Assert.That(Contrast(tree.UnfocusedSelectedForeColor, tree.UnfocusedSelectedBackColor), Is.GreaterThan(4.5));
        });
    }

    [Test]
    public void TheLinesOfTheTreeAreVisible()
    {
        using ConnectionTreeWindow window = new(new DockContent());
        ConnectionTree tree = window.ConnectionTree;

        Assert.That(Contrast(tree.TreeColumnRenderer.LinePen.Color, tree.BackColor), Is.GreaterThan(3));
    }

    // Windows draws these controls black on black when they are disabled, or with a white frame.
    [TestCase(typeof(SecurityPage))]
    [TestCase(typeof(BackupPage))]
    [TestCase(typeof(PluginsPage))]
    public void TheControlsOfThePageFollowTheTheme(Type pageType)
    {
        using OptionsPage page = (OptionsPage)Activator.CreateInstance(pageType);
        List<Control> controls = Descendants(page).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(controls.OfType<Button>(), Is.All.InstanceOf<HuherkoButton>());
            Assert.That(controls.OfType<GroupBox>(), Is.All.InstanceOf<HuherkoGroupBox>());
            Assert.That(controls.OfType<RadioButton>(), Is.All.InstanceOf<HuherkoRadioButton>());
            Assert.That(controls.OfType<TextBox>().Where(box => box.Parent is not UpDownBase).Select(box => box.BorderStyle),
                Is.All.EqualTo(BorderStyle.FixedSingle));
        });
    }

    [TestCase("vs2015darkNG")]
    [TestCase("vs2015lightNG")]
    public void TheAdministratorPartOfTheBackupPageHasThemeColors(string theme)
    {
        ThemeManager manager = ThemeManager.getInstance();
        manager.ActiveTheme = manager.getTheme(theme);
        using BackupPage page = new();

        List<Color> backgrounds = Descendants(page).Select(control => control.BackColor).ToList();

        Assert.That(backgrounds, Does.Not.Contain(Color.Salmon));
        Assert.That(backgrounds, Does.Contain(manager.ActiveTheme.ExtendedPalette.getColor("List_Header_Background")));
    }

    [Test]
    public void ThePluginListHasNoWhiteLines()
    {
        using PluginsPage page = new();

        Assert.That(page.Controls.OfType<ListView>().Single().GridLines, Is.False);
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(control => Descendants(control).Prepend(control));

    private static double Contrast(Color a, Color b)
    {
        double[] luminance = [Luminance(a), Luminance(b)];
        return (luminance.Max() + 0.05) / (luminance.Min() + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value)
        {
            double part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
