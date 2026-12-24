using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.Themes;
using mRemoteNG.UI.Controls;
using mRemoteNG.UI.Controls.PageSequence;
using NUnit.Framework;

namespace mRemoteNGTests.Themes;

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

    [Test]
    public void TheIpAddressBoxReadsTheFieldsItShows()
    {
        using MrngIpTextBox box = new();

        box.Text = "10.20.30.40";

        Assert.That(box.Octet1.Parent, Is.Not.Null);
        Assert.That(box.Text, Is.EqualTo("10.20.30.40"));
    }

    private static IEnumerable<Type> ThemedControls() =>
    [
        typeof(MrngButton), typeof(MrngCheckBox), typeof(MrngComboBox), typeof(MrngGroupBox), typeof(MrngIpTextBox),
        typeof(MrngLabel), typeof(MrngListView), typeof(MrngNumericUpDown), typeof(MrngPictureBox),
        typeof(MrngProgressBar), typeof(MrngRadioButton), typeof(MrngTextBox), typeof(SequencedControl)
    ];

    private static List<object> Subscribers()
    {
        FieldInfo field = typeof(ThemeManager).GetField("ThemeChangedEvent", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Delegate handlers = (Delegate)field.GetValue(ThemeManager.getInstance());
        return handlers?.GetInvocationList().Select(handler => handler.Target).ToList() ?? [];
    }
}
