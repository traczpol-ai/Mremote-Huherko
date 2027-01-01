using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Controls;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class VariableCompletionTests
{
    private Form _form;
    private TextBox _textBox;
    private VariableCompletion _completion;

    [SetUp]
    public void SetUp()
    {
        _textBox = new TextBox { Width = 200 };
        _form = new Form { ShowInTaskbar = false };
        _form.Controls.Add(_textBox);
        _form.Show();
        _completion = new VariableCompletion(_textBox);
    }

    [TearDown]
    public void TearDown()
    {
        _completion.Dispose();
        _form.Dispose();
    }

    private void Type(string text, int? caret = null)
    {
        _textBox.Text = text;
        _textBox.Select(caret ?? text.Length, 0);
        _completion.Offer();
    }

    [TestCase("%", true, "")]
    [TestCase("ssh %Ho", true, "Ho")]
    [TestCase("%!pass", true, "pass")]
    [TestCase("%-pass", true, "pass")]
    [TestCase("%Hostname% -p %Po", true, "Po")]
    [TestCase("", false, "")]
    [TestCase("host", false, "")]
    [TestCase("-", false, "")]
    [TestCase("%Hostname%", false, "")]
    [TestCase("%Hostname%port", false, "")]
    [TestCase("% x", false, "")]
    public void OnlyAVariableThatIsBeingTypedIsFound(string text, bool found, string prefix)
    {
        Assert.That(VariableCompletion.TryFindTyped(text, text.Length, out _, out string typed), Is.EqualTo(found));
        if (found) Assert.That(typed, Is.EqualTo(prefix));
    }

    [Test]
    public void ThePercentSignOffersEveryVariable()
    {
        Type("%");

        Assert.That(_completion.IsOpen, Is.True);
        Assert.That(_completion.Offered, Is.EqualTo(VariableCompletion.VariableNames));
    }

    [Test]
    public void TheFieldsOfTheUserAreOfferedAfterTheOthers()
    {
        string[] names = ["Site_2", "assetTag", "HOSTNAME", "AssetTag"];
        using var completion = new VariableCompletion(_textBox, () => names);
        _textBox.Text = "%";
        _textBox.Select(1, 0);
        completion.Offer();
        Assert.That(completion.Offered, Is.EqualTo(VariableCompletion.VariableNames.Concat(new[] { "assetTag", "Site_2" })));

        _textBox.Text = "%site_";
        _textBox.Select(6, 0);
        completion.Offer();
        completion.InsertSelected();
        Assert.That(_textBox.Text, Is.EqualTo("%Site_2%"));
    }

    [Test]
    public void FurtherLettersNarrowTheList()
    {
        Type("%u");
        Assert.That(_completion.Offered, Is.EqualTo(new[] { "Username", "UserField" }));

        Type("%usern");
        Assert.That(_completion.Offered, Is.EqualTo(new[] { "Username" }));

        Type("%usernx");
        Assert.That(_completion.IsOpen, Is.False);
    }

    [TestCase(Keys.Tab)]
    [TestCase(Keys.Enter)]
    public void TheChosenVariableReplacesWhatWasTyped(Keys key)
    {
        Type("-h %!ho -v", 7);
        Assert.That(_completion.HandleKey(key), Is.True);

        Assert.That(_textBox.Text, Is.EqualTo("-h %!Hostname% -v"));
        Assert.That(_textBox.SelectionStart, Is.EqualTo("-h %!Hostname%".Length));
        Assert.That(_completion.IsOpen, Is.False);
    }

    [Test]
    public void TheArrowsChooseAnotherVariable()
    {
        Type("%u");
        _completion.HandleKey(Keys.Down);
        _completion.HandleKey(Keys.Down);
        _completion.HandleKey(Keys.Enter);

        Assert.That(_textBox.Text, Is.EqualTo("%UserField%"));
    }

    [Test]
    public void EscapeClosesTheListAndChangesNothing()
    {
        Type("%u");

        Assert.That(_completion.HandleKey(Keys.Escape), Is.True);
        Assert.That(_completion.IsOpen, Is.False);
        Assert.That(_textBox.Text, Is.EqualTo("%u"));
    }

    [Test]
    public void KeysBelongToTheTextBoxWhileNothingIsOffered()
    {
        Assert.That(_completion.HandleKey(Keys.Enter), Is.False);
        Assert.That(_completion.HandleKey(Keys.Tab), Is.False);
    }

    [Test]
    public void EveryOfferedVariableIsKnownToTheParser()
    {
        var parser = new ExternalToolArgumentParser(new ConnectionInfo());

        foreach (string name in VariableCompletion.VariableNames)
            Assert.That(parser.ParseArguments($"%{name}%"), Is.Not.EqualTo($"%{name}%"), name);
    }
}
