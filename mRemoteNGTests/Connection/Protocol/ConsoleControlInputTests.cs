using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.Connection.Protocol;
using NUnit.Framework;

namespace mRemoteNGTests.Connection.Protocol;

// The WSL, PowerShell and Terminal protocols show their process in a ConsoleControl. No process is started
// here: the tests press Enter in the control and record what it would send.
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class ConsoleControlInputTests
{
    private ConsoleControl.ConsoleControl _console;
    private RichTextBox _textBox;
    private List<string> _sent;

    [SetUp]
    public void SetUp()
    {
        _console = new ConsoleControl.ConsoleControl();
        _sent = [];
        _console.OnConsoleInput += (_, args) => _sent.Add(args.Content);
        _textBox = _console.InternalRichTextBox;
    }

    [TearDown]
    public void TearDown() => _console.Dispose();

    [Test]
    public void WithoutThePreparationEnterBeforeAnyOutputThrows()
    {
        // The reason for PrepareInput. If this fails, the library has changed and the workaround can be reviewed.
        Show();

        var error = Assert.Throws<TargetInvocationException>(() => PressEnter());

        Assert.That(error.InnerException, Is.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void EnterBeforeAnyOutputDoesNotThrow()
    {
        _console.PrepareInput();
        Show();

        PressEnter();

        Assert.That(_sent, Is.EqualTo(new[] { "" }));
    }

    [Test]
    public void TextTypedBeforeAnyOutputIsSent()
    {
        _console.PrepareInput();
        Show();

        TypeText("whoami");
        PressEnter();

        Assert.That(_sent, Is.EqualTo(new[] { "whoami" }));
    }

    [Test]
    public void ACommandWithoutOutputIsNotSentAgain()
    {
        _console.PrepareInput();
        Show();

        TypeText("cd /tmp");
        PressEnter();
        TypeText("pwd");
        PressEnter();

        Assert.That(_sent, Is.EqualTo(new[] { "cd /tmp", "pwd" }));
        Assert.That(_textBox.Text, Is.EqualTo("cd /tmp\npwd\n"));
    }

    [Test]
    public void AfterOutputOnlyTheTypedTextIsSent()
    {
        _console.PrepareInput();
        Show();
        _console.WriteOutput("C:\\>", Color.White);

        TypeText("dir");
        PressEnter();

        Assert.That(_sent, Is.EqualTo(new[] { "dir" }));
        Assert.That(_textBox.Text, Is.EqualTo("C:\\>dir\n"));
    }

    [Test]
    public void EnterInsideTheOutputSendsAndChangesNothing()
    {
        _console.PrepareInput();
        Show();
        _console.WriteOutput("output", Color.White);
        _textBox.Select(2, 0);

        KeyEventArgs key = PressEnter();

        Assert.That(key.SuppressKeyPress, Is.True);
        Assert.That(_sent, Is.Empty);
        Assert.That(_textBox.Text, Is.EqualTo("output"));
    }

    // Creates the window handles and allows typing, as a started process does.
    private void Show()
    {
        _console.CreateControl();
        _ = _console.Handle;
        _ = _textBox.Handle;
        _textBox.ReadOnly = false;
    }

    private void TypeText(string text) => _textBox.SelectedText = text;

    // Raises KeyDown of the text box, which runs the handlers in the order in which they were added.
    private KeyEventArgs PressEnter()
    {
        var key = new KeyEventArgs(Keys.Return);
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
                       .Invoke(_textBox, [key]);
        return key;
    }
}
