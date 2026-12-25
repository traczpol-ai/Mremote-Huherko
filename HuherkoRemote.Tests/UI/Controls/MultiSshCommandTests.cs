using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.UI.Controls;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

public class MultiSshCommandTests
{
    [TestCase("rm -r /data/łódź")]
    [TestCase("echo óąęßд漢")]
    [TestCase("echo 😀")]
    [TestCase("")]
    public void TheWholeCommandIsTypedBeforeEnter(string command)
    {
        List<(int Message, int WParam)> posted = [];

        bool sent = MultiSshCommand.Send(command, (message, wParam) =>
        {
            posted.Add((message, wParam));
            return true;
        });

        Assert.That(sent, Is.True);
        Assert.That(posted[^1], Is.EqualTo((NativeMethods.WM_KEYDOWN, 13)));
        Assert.That(posted.SkipLast(1).All(message => message.Message == NativeMethods.WM_CHAR), Is.True);
        Assert.That(string.Concat(posted.SkipLast(1).Select(message => (char)message.WParam)), Is.EqualTo(command));
    }

    [Test]
    public void EnterIsNotPressedAfterAPartOfTheCommand()
    {
        int posted = 0;

        bool sent = MultiSshCommand.Send("rm -r /data/old", (_, _) => ++posted <= 5);

        Assert.That(sent, Is.False);
        Assert.That(posted, Is.EqualTo(6), "Messages were posted after one was refused.");
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void AWindowReceivesLettersOutsideLatin1()
    {
        using TextBox window = new();
        IntPtr handle = window.Handle;

        bool sent = MultiSshCommand.Send("zażółć д", (message, wParam) => NativeMethods.PostMessage(handle, message, new IntPtr(wParam), IntPtr.Zero));
        Application.DoEvents();

        Assert.That(sent, Is.True);
        Assert.That(window.Text, Is.EqualTo("zażółć д"));
    }

    [Test]
    public void TheArrowKeysGoThroughTheHistoryFromTheNewestCommand()
    {
        CommandHistory history = new(3);
        Assert.That(history.Previous(), Is.Null);
        Assert.That(history.Next(), Is.Null);

        foreach (string command in new[] { "dropped", "A", "B", "C" })
            history.Add(command);

        Assert.That(new[] { history.Previous(), history.Previous(), history.Previous(), history.Previous() }, Is.EqualTo(new[] { "C", "B", "A", null }));
        Assert.That(new[] { history.Next(), history.Next(), history.Next(), history.Next() }, Is.EqualTo(new[] { "B", "C", "", null }));
        Assert.That(history.Previous(), Is.EqualTo("C"));
    }

    [Test]
    public void TheOnlyCommandIsInTheHistory()
    {
        CommandHistory history = new(100);
        history.Add("only");

        Assert.That(history.Previous(), Is.EqualTo("only"));
    }
}
