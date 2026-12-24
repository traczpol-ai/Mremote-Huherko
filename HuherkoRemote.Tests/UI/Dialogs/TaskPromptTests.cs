using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App.Info;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.UI.Dialogs;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Dialogs;

[Apartment(ApartmentState.STA)]
public class TaskPromptTests
{
    [Test]
    public void APromptShowsWhatItWasGiven()
    {
        using TaskPromptForm form = Open(new TaskPrompt("Delete A&B?") { Content = "It cannot be undone." });

        Assert.Multiple(() =>
        {
            Assert.That(form.Text, Is.EqualTo(GeneralAppInfo.DisplayName));
            Assert.That(All<Label>(form).Select(label => label.Text), Is.EqualTo(new[] { "Delete A&B?", "It cannot be undone." }));
            Assert.That(All<Label>(form).Select(label => label.UseMnemonic), Is.All.False);
            Assert.That(form.AccessibleDescription, Is.EqualTo("Delete A&B? It cannot be undone."));
            Assert.That(All<CheckBox>(form), Is.Empty);
        });
    }

    [TestCase(false, DialogResult.Yes)]
    [TestCase(true, DialogResult.No)]
    public void EnterPressesTheDefaultButton(bool isNoDefault, DialogResult expected)
    {
        using TaskPromptForm form = Open(new TaskPrompt("Log off?") { Buttons = MessageBoxButtons.YesNo, IsNoDefault = isNoDefault });

        form.AcceptButton.PerformClick();

        Assert.That(form.GetAnswer(), Is.EqualTo(new TaskAnswer(expected, -1, false)));
        Assert.That(form.Visible, Is.False);
    }

    // Callers go on unless the answer is No, so closing the window must never count as agreement.
    [TestCase(MessageBoxButtons.OK, DialogResult.OK)]
    [TestCase(MessageBoxButtons.OKCancel, DialogResult.Cancel)]
    [TestCase(MessageBoxButtons.YesNo, DialogResult.No)]
    [TestCase(MessageBoxButtons.YesNoCancel, DialogResult.Cancel)]
    public void ClosingTheWindowDeclines(MessageBoxButtons buttons, DialogResult expected)
    {
        using TaskPromptForm form = Open(new TaskPrompt("Go on?") { Buttons = buttons });

        form.Close();

        Assert.That(form.GetAnswer().Button, Is.EqualTo(expected));
    }

    [Test]
    public void ACommandIsReportedByItsPosition()
    {
        using TaskPromptForm form = Open(new TaskPrompt("No file") { Commands = ["Create", "Open", "Exit"] });
        Assert.That(form.GetAnswer().Command, Is.EqualTo(-1));

        All<Button>(form).Single(button => button.Text == "Open").PerformClick();

        Assert.That(form.GetAnswer().Command, Is.EqualTo(1));
    }

    [Test]
    public void TheCheckBoxIsReported()
    {
        using TaskPromptForm form = Open(new TaskPrompt("Close?") { CheckBox = "Do not ask again", Buttons = MessageBoxButtons.YesNo });

        All<CheckBox>(form).Single().Checked = true;
        form.AcceptButton.PerformClick();

        Assert.That(form.GetAnswer(), Is.EqualTo(new TaskAnswer(DialogResult.Yes, -1, true)));
    }

    [Test]
    public void DetailsAreShownAfterAClick()
    {
        using TaskPromptForm form = Open(new TaskPrompt("Failed") { Details = "Timeout expired" });
        TextBox details = All<TextBox>(form).Single();
        int height = form.Height;
        Assert.That(details.Visible, Is.False);

        All<Button>(form).Single(button => button.Text == Language.Details).PerformClick();

        Assert.That(details.Visible, Is.True);
        Assert.That(details.Text, Is.EqualTo("Timeout expired"));
        Assert.That(form.Height, Is.GreaterThan(height));
    }

    private static TaskPromptForm Open(TaskPrompt prompt)
    {
        TaskPromptForm form = new(prompt);
        form.Show();
        return form;
    }

    private static IEnumerable<T> All<T>(Control parent) => Descendants(parent).OfType<T>();

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));
}
