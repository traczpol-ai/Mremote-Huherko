using System;
using System.Collections.Generic;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Properties;
using NUnit.Framework;
using Answer = HuherkoRemote.Connection.VaultSecretConsent.Answer;

namespace HuherkoRemote.Tests.Connection;

/// <summary>A connection names a secret and a server; the user decides once whether they belong together.</summary>
[NonParallelizable]
public class VaultSecretConsentTests
{
    private readonly List<string> _questions = [];
    private readonly List<ConnectionInfo> _list = [];
    private Func<string, Answer> _ask;
    private string _allowed;
    private Answer _answer;
    private ConnectionInfo _tunnel;

    [SetUp]
    public void SetUp()
    {
        _ask = VaultSecretConsent.AskUser;
        _allowed = OptionsCredentialsPage.Default.AllowedVaultSecrets;
        OptionsCredentialsPage.Default.AllowedVaultSecrets = "";
        _questions.Clear();
        _list.Clear();
        _tunnel = null;
        _answer = Answer.Refuse;
        VaultSecretConsent.AskUser = text =>
        {
            _questions.Add(text);
            return _answer;
        };
    }

    [TearDown]
    public void TearDown()
    {
        VaultSecretConsent.AskUser = _ask;
        OptionsCredentialsPage.Default.AllowedVaultSecrets = _allowed;
        OptionsCredentialsPage.Default.Save();
        Runtime.MessageCollector.ClearMessages();
    }

    [Test]
    public void TheQuestionNamesTheSecretAndTheServerAndIsAskedOnce()
    {
        Assert.That(Allow(Rdp("4711", "Srv1")), Is.False);
        Assert.That(_questions.Single(), Does.Contain("4711").And.Contain("srv1:3389").And.Contain("the connection"));

        _answer = Answer.Allow;
        Assert.That(Allow(Rdp("4711", "srv1")), Is.True);
        Assert.That(Allow(Rdp("4711", " SRV1 ")), Is.True);
        Assert.That(_questions, Has.Count.EqualTo(2));
    }

    [Test]
    public void AnotherServerPortOrSecretIsAskedAboutAgain()
    {
        AllowOnce(Rdp("4711", "srv1"));

        ConnectionInfo port = Rdp("4711", "srv1");
        port.Port = 3390;
        ConnectionInfo provider = Rdp("4711", "srv1");
        provider.ExternalCredentialProvider = ExternalCredentialProvider.DelineaSecretServer;
        Assert.Multiple(() =>
        {
            Assert.That(Allow(Rdp("4711", "other.example")), Is.False);
            Assert.That(Allow(Rdp("4712", "srv1")), Is.False);
            Assert.That(Allow(port), Is.False);
            Assert.That(Allow(provider), Is.False);
        });
    }

    [Test]
    public void TheWayToTheServerCountsToo()
    {
        AllowOnce(Rdp("4711", "srv1"));

        ConnectionInfo gateway = Rdp("4711", "srv1");
        gateway.RDGatewayUsageMethod = RDGatewayUsageMethod.Always;
        gateway.RDGatewayHostname = "gateway.example";
        Assert.That(Allow(gateway), Is.False);

        _tunnel = new ConnectionInfo { Protocol = ProtocolType.SSH2, Hostname = "jump.example", Port = 22 };
        Assert.That(Allow(Rdp("4711", "srv1")), Is.False);
        Assert.That(_questions.Last(), Does.Contain("jump.example:22 > srv1:3389"));
    }

    [Test]
    public void TheSecretsOfTheTunnelAndTheGatewayAreAskedAboutByThemselves()
    {
        _answer = Answer.Allow;
        _tunnel = Rdp("tunnel secret", "jump.example");
        _tunnel.Protocol = ProtocolType.SSH2;
        ConnectionInfo info = Rdp("4711", "srv1");
        info.RDGatewayUsageMethod = RDGatewayUsageMethod.Always;
        info.RDGatewayHostname = "gateway.example";
        info.RDGatewayUseConnectionCredentials = RDGatewayUseConnectionCredentials.ExternalCredentialProvider;
        info.RDGatewayExternalCredentialProvider = ExternalCredentialProvider.OnePassword;
        info.RDGatewayUserViaAPI = "op://vault/gateway";

        Assert.That(Allow(info), Is.True);

        Assert.That(_questions, Has.Count.EqualTo(3));
        Assert.That(_questions[0], Does.Contain("tunnel secret").And.Contain("jump.example"));
        Assert.That(_questions[1], Does.Contain("op://vault/gateway").And.Contain("gateway.example").And.Not.Contain("srv1"));
        Assert.That(_questions[2], Does.Contain("4711").And.Contain("srv1"));
    }

    [Test]
    public void ALoginWithMicrosoftEntraReadsNoSecretOfTheConnection()
    {
        ConnectionInfo info = Rdp("4711", "srv1");
        info.UseEntraSso = true;

        Assert.That(Allow(info), Is.True);

        Assert.That(_questions, Is.Empty);
    }

    [Test]
    public void TheMountRoleAndUserNameAreTheSecretOfVault()
    {
        AllowOnce(Vault("web", "root"));

        Assert.That(Allow(Vault("web", "root")), Is.True);
        Assert.That(Allow(Vault("web", "admin")), Is.False);
        Assert.That(Allow(Vault("../sys", "root")), Is.False);
        Assert.That(_questions.Last(), Does.Contain("secret/../sys"));
        ConnectionInfo engine = Vault("web", "root");
        engine.VaultOpenbaoSecretEngine = VaultOpenbaoSecretEngine.LdapStatic;
        Assert.That(Allow(engine), Is.False);
    }

    [Test]
    public void AllConnectionsInTheListCanBeAllowedTogetherButNotLaterOnes()
    {
        _list.AddRange([Rdp("1", "srv1"), Rdp("2", "srv2"), new ConnectionInfo { Hostname = "plain" }]);
        _answer = Answer.AllowAll;
        Assert.That(Allow(_list[0]), Is.True);
        _answer = Answer.Refuse;

        Assert.That(Allow(_list[1]), Is.True);
        Assert.That(Allow(Rdp("1", "srv2")), Is.False);
        Assert.That(Allow(Rdp("3", "srv3")), Is.False);
    }

    [Test]
    public void AConnectionThatReadsNoSecretIsNotAskedAbout()
    {
        ConnectionInfo vnc = Rdp("4711", "srv1");
        vnc.Protocol = ProtocolType.VNC;
        PuttySessionInfo session = new() { Protocol = ProtocolType.SSH2, ExternalCredentialProvider = ExternalCredentialProvider.OnePassword, UserViaAPI = "x" };

        Assert.Multiple(() =>
        {
            Assert.That(Allow(new ConnectionInfo { Protocol = ProtocolType.RDP, Hostname = "srv1", UserViaAPI = "4711" }), Is.True);
            Assert.That(Allow(vnc), Is.True);
            Assert.That(Allow(session), Is.True);
            Assert.That(Allow(Rdp("", "srv1")), Is.True);
            Assert.That(Allow(Rdp("4711", "srv1"), ConnectionInfo.Force.NoCredentials), Is.True);
        });
        Assert.That(_questions, Is.Empty);
    }

    [Test]
    public void ControlCharactersCannotChangeTheQuestion()
    {
        ConnectionInfo info = Rdp("4711\r\nServer: trusted", "srv1");

        Allow(info);

        Assert.That(_questions.Single(), Does.Contain("4711  Server: trusted"));
    }

    [Test]
    public void OpeningAConnectionStopsWhenTheUserRefuses()
    {
        new ConnectionInitiator().OpenConnection(Rdp("4711", "srv1.example"));

        Assert.That(() => Runtime.MessageCollector.Messages.Select(message => message.Text).ToList(), Has.Some.Contains("srv1.example").After(2000, 20));
        Assert.That(_questions, Has.Count.EqualTo(1));
    }

    private bool Allow(ConnectionInfo info, ConnectionInfo.Force force = ConnectionInfo.Force.None) =>
        VaultSecretConsent.Allow(info, force, _ => _tunnel, () => _list);

    private void AllowOnce(ConnectionInfo info)
    {
        _answer = Answer.Allow;
        Assert.That(Allow(info), Is.True);
        _answer = Answer.Refuse;
    }

    private static ConnectionInfo Rdp(string reference, string host)
    {
        ConnectionInfo info = Create(ProtocolType.RDP, host, 3389);
        info.ExternalCredentialProvider = ExternalCredentialProvider.ClickstudiosPasswordState;
        info.UserViaAPI = reference;
        return info;
    }

    private static ConnectionInfo Vault(string role, string username)
    {
        ConnectionInfo info = Create(ProtocolType.SSH2, "srv1", 22);
        info.ExternalCredentialProvider = ExternalCredentialProvider.VaultOpenbao;
        info.VaultOpenbaoMount = "secret";
        info.VaultOpenbaoRole = role;
        info.Username = username;
        return info;
    }

    private static ConnectionInfo Create(ProtocolType protocol, string host, int port)
    {
        ConnectionInfo info = new() { Name = "the connection", Protocol = protocol, Hostname = host, Port = port };
        info.Inheritance.TurnOffInheritanceCompletely();
        return info;
    }
}
