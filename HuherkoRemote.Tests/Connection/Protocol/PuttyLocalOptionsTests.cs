using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Threading;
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
    public void GuardedOptionIsFound(string sshOptions, string expected)
    {
        Assert.That(PuttyLocalOptions.Find(sshOptions), Is.EqualTo(new[] { expected }));
    }

    [TestCase((string)null)]
    [TestCase("")]
    [TestCase("-C -N -L 8080:localhost:80 -D 1080 -A")]
    [TestCase("-i \"C:\\my keys\\proxycmd.ppk\"")]
    [TestCase("-load proxycmd")]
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
