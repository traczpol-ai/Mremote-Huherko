using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.UI.Panels;
using HuherkoRemote.UI.Tabs;
using HuherkoRemote.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;
using WeifenLuo.WinFormsUI.ThemeVS2015;

namespace HuherkoRemote.Tests.UI.Panels;

[Apartment(ApartmentState.STA)]
public class SessionPanelStoreTests
{
    private static readonly FloatingPanelPlacement Somewhere = new(new Rectangle(-20, 30, 400, 300), true);

    private string _path;
    private SessionPanelStore _store;

    [SetUp]
    public void SetUp()
    {
        Runtime.MessageCollector.ClearMessages();
        _path = FileTestHelpers.NewTempFilePath(".xml");
        _store = new SessionPanelStore(_path);
    }

    [TearDown]
    public void TearDown()
    {
        Runtime.MessageCollector.ClearMessages();
        FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(_path));
    }

    [Test]
    public void WhatWasSavedIsReadAgain()
    {
        Assert.That(_store.Load().Connections, Is.Empty);

        _store.Save(new SessionPanels(new Dictionary<string, string> { ["1"] = "A & <B>", ["2"] = "General" },
                                      new Dictionary<string, FloatingPanelPlacement> { ["A & <B>"] = Somewhere }));
        SessionPanels read = _store.Load();

        Assert.That((read.PanelOf("1"), read.PanelOf("2"), read.PanelOf("3")), Is.EqualTo(("A & <B>", "General", (string)null)));
        Assert.That(read.PlacementOf("A & <B>"), Is.EqualTo(Somewhere));
        Assert.That(read.PlacementOf("General") ?? read.PlacementOf(null), Is.Null);
    }

    [TestCase("<SessionPanels", true)]
    [TestCase("<Other><Connection Id='1' Panel='A'/></Other>", false)]
    [TestCase("<SessionPanels><Connection Id='' Panel='A'/><Connection Id='1'/><Floating Panel='A' Bounds='1,2,0,4'/><Floating Panel='B' Bounds='1,2,x,4'/><Floating Panel='C'/></SessionPanels>", false)]
    public void ADamagedFileIsLikeNone(string content, bool isReported)
    {
        File.WriteAllText(_path, content);
        SessionPanels read = _store.Load();

        Assert.That(read.Connections, Is.Empty);
        Assert.That(read.Floating, Is.Empty);
        Assert.That(Runtime.MessageCollector.Messages.Any(), Is.EqualTo(isReported));
    }

    [Test]
    public void ThePanelsThatAreOpenNowAreSavedWithThoseThatStillWait()
    {
        _store.Save(new SessionPanels(new Dictionary<string, string> { ["waits"] = "Later", ["closed"] = "Later" },
                                      new Dictionary<string, FloatingPanelPlacement> { ["Later"] = Somewhere }));
        using Form form = ShowPanels(out DockPanel dockPanel);
        using ConnectionWindow docked = new(new DockContent(), "A && B");
        docked.Show(dockPanel, DockState.Document);
        ConnectionInfo first = new() { Name = "first" };
        ConnectionInfo copy = new() { Name = "first" };
        AddTab(docked, copy).Tag = new InterfaceControl(new Panel(), null, copy) { OriginalInfo = first };
        using ConnectionWindow floating = new(new DockContent(), "Floating");
        floating.ShowFloating(dockPanel, new FloatingPanelPlacement(new Rectangle(50, 60, 300, 200), false));
        ConnectionInfo second = new() { Name = "second" };
        AddTab(floating, second);

        _store.SaveSession([docked, floating], ["waits"]);
        SessionPanels read = _store.Load();

        Assert.That(read.Connections, Is.EquivalentTo(new Dictionary<string, string>
        {
            [first.ConstantID] = "A & B", [second.ConstantID] = "Floating", ["waits"] = "Later"
        }));
        Assert.That(read.Floating.Keys, Is.EquivalentTo(new[] { "Floating", "Later" }));
        Assert.That(read.PlacementOf("Floating").Bounds, Is.EqualTo(floating.DockHandler.FloatPane.FloatWindow.Bounds));
        Assert.That(read.PlacementOf("Later"), Is.EqualTo(Somewhere));
    }

    [TestCase(10, 20, 300, 200, 10, 20, 300, 200, Description = "It fits")]
    [TestCase(800, -50, 300, 200, 700, 0, 300, 200, Description = "A part is outside")]
    [TestCase(1100, 20, 300, 200, 1100, 20, 300, 200, Description = "On the other screen")]
    [TestCase(5000, 5000, 400, 200, 300, 300, 400, 200, Description = "That screen is gone")]
    [TestCase(-10, -10, 3000, 3000, 0, 0, 1000, 800, Description = "Larger than the screen")]
    public void AWindowComesBackWhereItCanBeSeen(int x, int y, int width, int height, int newX, int newY, int newWidth, int newHeight)
    {
        Rectangle primary = new(0, 0, 1000, 800);
        Assert.That(FloatWindowBounds.KeepOnScreen(new Rectangle(x, y, width, height), [primary, new Rectangle(1000, 0, 800, 600)], primary),
                    Is.EqualTo(new Rectangle(newX, newY, newWidth, newHeight)));
    }

    private static Form ShowPanels(out DockPanel dockPanel)
    {
        Form form = new() { Width = 800, Height = 600, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000) };
        dockPanel = new DockPanel { Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow, Theme = new VS2015LightTheme() };
        form.Controls.Add(dockPanel);
        form.Show();
        return form;
    }

    private static ConnectionTab AddTab(ConnectionWindow panel, ConnectionInfo connection)
    {
        ConnectionTab tab = panel.AddConnectionTab(connection);
        tab.protocolClose = true;
        return tab;
    }
}
