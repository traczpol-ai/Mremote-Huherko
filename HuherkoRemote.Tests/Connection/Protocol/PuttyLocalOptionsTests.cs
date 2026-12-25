using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.SSH;
using HuherkoRemote.UI.Window;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Tests.Connection.Protocol;

[TestFixture]
[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)]
public class PuttyLocalOptionsTests
{
    private Func<string, bool> _ask;
    private List<string> _questions;
    private bool _answer;

    [SetUp]
    public void SetUp()
    {
        _ask = PuttyLocalOptions.AskUser;
        _questions = [];
        _answer = false;
        PuttyLocalOptions.AskUser = question =>
        {
            _questions.Add(question);
            return _answer;
        };
    }

    [TearDown]
    public void TearDown() => PuttyLocalOptions.AskUser = _ask;

    [TestCase("-proxycmd calc.exe", "-proxycmd calc.exe")]
    [TestCase("-C -proxycmd \"cmd /c echo x\" -N", "-proxycmd cmd /c echo x")]
    [TestCase("\"-proxycmd\" calc.exe", "-proxycmd calc.exe")]
    [TestCase("'-proxycmd' calc.exe", "-proxycmd calc.exe")]
    [TestCase("-C\t-proxycmd\tcalc.exe", "-proxycmd calc.exe")]
    [TestCase("--proxycmd calc.exe", "--proxycmd calc.exe")]
    [TestCase("-PROXYCMD calc.exe", "-PROXYCMD calc.exe")]
    [TestCase("-preconnectcommand calc.exe", "-preconnectcommand calc.exe")]
    [TestCase("-auth-plugin calc.exe", "-auth-plugin calc.exe")]
    [TestCase("-auth_plugin calc.exe", "-auth_plugin calc.exe")]
    [TestCase("-sessionlog C:\\x.bat", "-sessionlog C:\\x.bat")]
    [TestCase("-sshlog C:\\x.log", "-sshlog C:\\x.log")]
    [TestCase("-sshrawlog C:\\x.log", "-sshrawlog C:\\x.log")]
    [TestCase("-proxycmd", "-proxycmd")]
    [TestCase("-m C:\\commands.txt", "-m C:\\commands.txt")]
    [TestCase("-pwfile C:\\secret.txt", "-pwfile C:\\secret.txt")]
    [TestCase("-R 8080:intranet:80", "-R 8080:intranet:80")]
    [TestCase("-N -D 1080 -C", "-D 1080")]
    [TestCase("-nc intranet:80", "-nc intranet:80")]
    [TestCase("-hostkey SHA256:x", "-hostkey SHA256:x")]
    [TestCase("-C -A", "-A")]
    [TestCase("-X", "-X")]
    [TestCase("-share", "-share")]
    [TestCase("-L 0.0.0.0:8080:localhost:80", "-L 0.0.0.0:8080:localhost:80")]
    [TestCase("-L 0:8080:localhost:80", "-L 0:8080:localhost:80")]
    [TestCase("-L *:8080:localhost:80", "-L *:8080:localhost:80")]
    [TestCase("-i \\\\server.example\\share\\key.ppk", "-i \\\\server.example\\share\\key.ppk")]
    [TestCase("-i //server.example/share/key.ppk", "-i //server.example/share/key.ppk")]
    [TestCase("-option-of-a-later-version", "-option-of-a-later-version")]
    [TestCase("2222", "2222")]
    [TestCase("-i", "-i")]
    public void GuardedOptionIsFound(string sshOptions, string expected)
    {
        Assert.That(PuttyLocalOptions.Find(sshOptions), Is.EqualTo(new[] { expected }));
    }

    [Test]
    public void OptionInThePlaceOfAValueIsAskedAboutItself()
    {
        Assert.That(PuttyLocalOptions.Find("-i -m C:\\commands.txt"),
                    Is.EqualTo(new[] { "-i -m", "-m C:\\commands.txt" }));
        Assert.That(PuttyLocalOptions.Find("-A -R 1:a:2"), Is.EqualTo(new[] { "-A -R", "-R 1:a:2" }));
    }

    [TestCase((string)null)]
    [TestCase("")]
    [TestCase("-C -N -L 8080:localhost:80 -L 5000:[2001:db8::1]:3389")]
    [TestCase("-i \"C:\\my keys\\proxycmd.ppk\"")]
    [TestCase("-load proxycmd")]
    [TestCase("-ssh -2 -4 -T -x -a -noagent -no-trivial-auth")]
    [TestCase("-l jan -P 2222 -pw m")]
    [TestCase(" -L 50123:server.example:3389")]
    public void OrdinaryOptionsAreNotAskedAbout(string sshOptions)
    {
        Assert.That(PuttyLocalOptions.Allow(new ConnectionInfo { Hostname = "host", SSHOptions = sshOptions }), Is.True);
        Assert.That(_questions, Is.Empty);
    }

    [Test]
    public void RefusalIsNotRemembered()
    {
        ConnectionInfo info = new() { Hostname = "host", SSHOptions = "-proxycmd pr07-refused" };

        Assert.That(PuttyLocalOptions.Allow(info), Is.False);
        Assert.That(PuttyLocalOptions.Allow(info), Is.False);
        Assert.That(_questions, Has.Count.EqualTo(2));
        Assert.That(_questions[0], Does.Contain("-proxycmd pr07-refused"));
    }

    [TestCase("-pw -pr07secret")]
    [TestCase("-pw one pr07secret")]
    [TestCase("-m pr07secret")]
    public void RefusalLogsNoValues(string sshOptions)
    {
        Assert.That(PuttyLocalOptions.Allow(new ConnectionInfo { Hostname = "host", SSHOptions = sshOptions }), Is.False);
        Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Text), Has.None.Contains("pr07secret"));
    }

    [Test]
    public void ConsentCoversOnlyTheSameCommand()
    {
        _answer = true;
        Assert.That(PuttyLocalOptions.Allow(new ConnectionInfo { Hostname = "a", SSHOptions = "-proxycmd pr07-allowed" }), Is.True);

        _answer = false;
        Assert.That(PuttyLocalOptions.Allow(new ConnectionInfo { Hostname = "b", SSHOptions = "-C -proxycmd pr07-allowed" }), Is.True);
        Assert.That(PuttyLocalOptions.Allow(new ConnectionInfo { Hostname = "a", SSHOptions = "-proxycmd pr07-other" }), Is.False);
        Assert.That(_questions, Has.Count.EqualTo(2));
    }

    [Test]
    public void HostnameThatIsAnOptionIsRefusedWithoutAQuestion()
    {
        _answer = true;

        Assert.That(PuttyLocalOptions.Allow(new ConnectionInfo { Hostname = "-proxycmd" }), Is.False);
        Assert.That(_questions, Is.Empty);
    }

    [TestCase("host", "-proxycmd pr07-connect")]
    [TestCase("-proxycmd", "calc.exe")]
    public void PuttyIsNotStartedWithoutConsent(string hostname, string sshOptions)
    {
        using ArgvProbe probe = ArgvProbe.Create();
        string puttyPath = PuttyBase.PuttyPath;
        try
        {
            PuttyBase.PuttyPath = probe.Path;
            ConnectionInfo info = new() { Hostname = hostname, SSHOptions = sshOptions };
            ProtocolSSH2 protocol = new();
            protocol.InterfaceControl = new InterfaceControl(new ConnectionWindow(new DockContent()), protocol, info);

            Assert.That(protocol.Connect(), Is.False);
            Assert.That(probe.WasStarted(3_000), Is.False);
        }
        finally
        {
            PuttyBase.PuttyPath = puttyPath;
        }
    }
}
