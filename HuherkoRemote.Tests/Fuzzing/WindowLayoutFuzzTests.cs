using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Settings;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Tests.Fuzzing;

/// <summary>
/// Damaged pnlLayout.xml. DockPanelLayoutLoader catches every exception and the program starts with the default
/// layout, so only a hang or the end of the process is an error here.
/// </summary>
[Apartment(ApartmentState.STA)]
[NonParallelizable]
[Category("Fuzzing")]
public class WindowLayoutFuzzTests
{
    [Test]
    public void WindowLayout()
    {
        Assert.That(LoadContents(ValidLayout), Is.EqualTo(2));

        Fuzz.Run("window layout", random => Damage.Xml(random, ValidLayout), xml => LoadContents(xml), _ => true, share: 0.2);
    }

    private static int LoadContents(string xml)
    {
        using Form form = new();
        using DockPanel panel = NewPanel(form);
        using MemoryStream stream = new(Encoding.Unicode.GetBytes(xml));
        panel.LoadFromXml(stream, name => name.StartsWith("Window") ? new DockContent() : null);
        return panel.Contents.Count;
    }

    [Test]
    public void NamesOfWindows()
    {
        Fuzz.Run("names of windows", random => (random.Next(2) == 0 ? "mRemoteNG." : "") + Damage.Value(random), name =>
            Fuzz.Expect(!DockPanelLayoutLoader.ToCurrentTypeName(name).StartsWith("mRemoteNG."), "The earlier name is kept."), _ => false);
    }

    private const string ValidLayout =
            """
            <?xml version="1.0" encoding="utf-16"?>
            <DockPanel FormatVersion="1.0" DockLeftPortion="0.25" DockRightPortion="0.25" DockTopPortion="0.25" DockBottomPortion="0.25" ActiveDocumentPane="-1" ActivePane="0">
              <Contents Count="2">
                <Content ID="0" PersistString="Window0" AutoHidePortion="0.25" IsHidden="False" IsFloat="False" />
                <Content ID="1" PersistString="Window1" AutoHidePortion="0.25" IsHidden="False" IsFloat="False" />
              </Contents>
              <Panes Count="2">
                <Pane ID="0" DockState="DockLeft" ActiveContent="0"><Contents Count="1"><Content ID="0" RefID="0" /></Contents></Pane>
                <Pane ID="1" DockState="DockBottom" ActiveContent="1"><Contents Count="1"><Content ID="0" RefID="1" /></Contents></Pane>
              </Panes>
              <DockWindows>
                <DockWindow ID="0" DockState="Document" ZOrderIndex="0"><NestedPanes Count="0" /></DockWindow>
                <DockWindow ID="1" DockState="DockLeft" ZOrderIndex="1"><NestedPanes Count="1"><Pane ID="0" RefID="0" PrevPane="-1" Alignment="Bottom" Proportion="0.5" /></NestedPanes></DockWindow>
                <DockWindow ID="2" DockState="DockRight" ZOrderIndex="2"><NestedPanes Count="0" /></DockWindow>
                <DockWindow ID="3" DockState="DockTop" ZOrderIndex="3"><NestedPanes Count="0" /></DockWindow>
                <DockWindow ID="4" DockState="DockBottom" ZOrderIndex="4"><NestedPanes Count="1"><Pane ID="0" RefID="1" PrevPane="-1" Alignment="Right" Proportion="0.5" /></NestedPanes></DockWindow>
              </DockWindows>
              <FloatWindows Count="0" />
            </DockPanel>
            """;

    private static DockPanel NewPanel(Form form)
    {
        DockPanel panel = new() { Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow, Theme = new VS2015LightTheme() };
        form.Controls.Add(panel);
        return panel;
    }
}
