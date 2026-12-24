using System.Threading;
using System.Windows;
using System.Windows.Controls;
using HuherkoRemote.UI.Forms;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class FrmSplashScreenNewTests
{
    [Test]
    public void TheLineWithTheVersionIsNotCutOff()
    {
        FrmSplashScreenNew splash = new();
        UIElement content = (UIElement)splash.Content;
        content.Measure(new Size(splash.Width, splash.Height));
        content.Arrange(new Rect(0, 0, splash.Width, splash.Height));

        Label version = (Label)splash.FindName("lblLogoPartD");
        Label origin = (Label)splash.FindName("lblLogoPartC");
        Label measured = new()
        {
            Content = version.Content,
            FontFamily = version.FontFamily,
            FontSize = version.FontSize,
            Padding = version.Padding
        };
        measured.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Assert.That(version.ActualHeight, Is.GreaterThanOrEqualTo(measured.DesiredSize.Height));
        Assert.That(version.Margin.Top + version.ActualHeight, Is.LessThanOrEqualTo(origin.Margin.Top));
    }
}
