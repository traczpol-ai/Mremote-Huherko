using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection.Protocol;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

// The WSL, PowerShell and Terminal protocols show their process in a ConsoleControl. The tests of Enter start
// no process: they press Enter in the control and record what it would send. The tests of line endings start
// Windows PowerShell, which only saves the input it receives.
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class ConsoleControlInputTests
{
    private ConsoleControl.ConsoleControl _console;
    private RichTextBox _textBox;
    private List<string> _sent;
    private List<string> _copied;

    [SetUp]
    public void SetUp()
    {
        _console = new ConsoleControl.ConsoleControl();
        _sent = [];
        _copied = [];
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

    [Test]
    public void ByDefaultTheLinesSentToAProcessEndWithCarriageReturnAndLineFeed()
    {
        // The reason for UseUnixLineEndings.
        Assert.That(ReceivedByAProcess(unixLineEndings: false), Does.EndWith("whoami\r\npwd\r\n"));
    }

    [Test]
    public void WithUnixLineEndingsAProcessReceivesNoCarriageReturn()
    {
        string received = ReceivedByAProcess(unixLineEndings: true);

        Assert.That(received, Does.EndWith("whoami\npwd\n"));
        Assert.That(received, Does.Not.Contain("\r"));
    }

    [Test]
    public void UnixLineEndingsWithoutAProcessDoNothing()
    {
        Assert.DoesNotThrow(() => _console.UseUnixLineEndings());
    }

    [Test]
    public void UnixLineEndingsAfterAProcessWhichDidNotStartDoNothing()
    {
        _console.StartProcess(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.exe"), "");

        Assert.DoesNotThrow(() => _console.UseUnixLineEndings());
    }

    // Starts a process which saves the bytes of its input to a file, sends two lines the way the console does
    // and returns what arrived.
    private string ReceivedByAProcess(bool unixLineEndings)
    {
        string file = Path.Combine(Path.GetTempPath(), $"console-input-{Guid.NewGuid():N}.bin");
        string script = "$copy = New-Object System.IO.MemoryStream; " +
                        "[Console]::OpenStandardInput().CopyTo($copy); " +
                        $"[System.IO.File]::WriteAllBytes('{file.Replace("'", "''")}', $copy.ToArray())";
        string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        Process process = null;
        try
        {
            // The script holds no double quotes.
            _console.StartProcess(powershell, $"-NoProfile -NonInteractive -Command \"{script}\"");
            process = _console.ProcessInterface.Process;
            Assert.That(process, Is.Not.Null);

            if (unixLineEndings) _console.UseUnixLineEndings();
            _console.ProcessInterface.WriteInput("whoami");
            _console.ProcessInterface.WriteInput("pwd");
            process.StandardInput.Close();

            Assert.That(process.WaitForExit(60000), Is.True, "the process did not end");
            return Encoding.ASCII.GetString(File.ReadAllBytes(file));
        }
        finally
        {
            if (process is { HasExited: false }) process.Kill();
            File.Delete(file);
        }
    }

    [Test]
    public void ARightClickPastesAtTheEndOfTheInput()
    {
        _console.ForeColor = Color.Lime;
        PrepareWithClipboard("whoami\r\n");
        Show();
        _console.WriteOutput("$ ", Color.White);
        _textBox.Select(0, 0);

        Click(MouseButtons.Right);

        Assert.That(_textBox.Text, Is.EqualTo("$ whoami"));
        Assert.That(_sent, Is.Empty);
        _textBox.Select(2, 1);
        Assert.That(_textBox.SelectionColor.ToArgb(), Is.EqualTo(Color.Lime.ToArgb()));
        _textBox.Select(_textBox.TextLength, 0);
        PressEnter();
        Assert.That(_sent, Is.EqualTo(new[] { "whoami" }));
    }

    [Test]
    public void ARightClickOnSelectedTextCopiesIt()
    {
        PrepareWithClipboard("not to be pasted");
        Show();
        _console.WriteOutput("first\nsecond\n", Color.White);
        _textBox.Select(0, "first\nsecond".Length);

        Click(MouseButtons.Right);

        Assert.That(_copied, Is.EqualTo(new[] { "first" + Environment.NewLine + "second" }));
        Assert.That(_textBox.Text, Is.EqualTo("first\nsecond\n"));
        Assert.That(_textBox.SelectionLength, Is.Zero);
        Assert.That(_textBox.SelectionStart, Is.EqualTo(_textBox.TextLength));
    }

    [Test]
    public void ARightClickPastesNothingBeforeTheProcessStarts()
    {
        PrepareWithClipboard("whoami");

        Click(MouseButtons.Right);

        Assert.That(_textBox.Text, Is.Empty);
    }

    // Prepares the console as the protocols do, with a clipboard which holds the given text.
    private void PrepareWithClipboard(string text)
    {
        _console.PrepareInput();
        _console.AddRightClickCopyAndPaste(() => text, _copied.Add);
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

    private void Click(MouseButtons button) =>
        typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)
                       .Invoke(_textBox, [new MouseEventArgs(button, 1, 0, 0, 0)]);

    // Raises KeyDown of the text box, which runs the handlers in the order in which they were added.
    private KeyEventArgs PressEnter()
    {
        var key = new KeyEventArgs(Keys.Return);
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
                       .Invoke(_textBox, [key]);
        return key;
    }
}
