using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls;
using HuherkoRemote.UI.Controls.PageSequence;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Themes;

// The theme manager lives as long as the program: a control that stays subscribed is never freed.
[Apartment(ApartmentState.STA)]
public class ThemeSubscriptionTests
{
    [TestCaseSource(nameof(ThemedControls))]
    public void ADisposedControlNoLongerFollowsTheTheme(Type type)
    {
        Control control = (Control)Activator.CreateInstance(type, true);
        Assert.That(Subscribers(), Does.Contain(control), "the control does not follow the theme at all");

        control.Dispose();

        Assert.That(Subscribers(), Does.Not.Contain(control));
    }

    private static IEnumerable<Type> ThemedControls() =>
    [
        typeof(HuherkoButton), typeof(HuherkoCheckBox), typeof(HuherkoComboBox), typeof(HuherkoGroupBox),
        typeof(HuherkoLabel), typeof(HuherkoListView), typeof(HuherkoNumericUpDown), typeof(HuherkoPictureBox),
        typeof(HuherkoProgressBar), typeof(HuherkoRadioButton), typeof(HuherkoTextBox), typeof(SequencedControl)
    ];

    private static List<object> Subscribers()
    {
        FieldInfo field = typeof(ThemeManager).GetField("ThemeChangedEvent", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Delegate handlers = (Delegate)field.GetValue(ThemeManager.getInstance());
        return handlers?.GetInvocationList().Select(handler => handler.Target).ToList() ?? [];
    }
}
