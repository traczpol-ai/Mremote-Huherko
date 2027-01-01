using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Container;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Plugins;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Credential.Personal;

/// <summary>Which login a session gets in a list in which every user has their own, and what is asked before.</summary>
[NonParallelizable]
public class PersonalLoginsTests
{
    private PersonalLoginsSandbox _user;
    private RootNodeInfo _root;
    private ContainerInfo _folder;
    private ContainerInfo _subfolder;
    private ConnectionInfo _connection;

    [SetUp]
    public void SetUp()
    {
        _user = new PersonalLoginsSandbox();
        _root = PersonalLoginsSandbox.Root();
        _folder = new ContainerInfo { Name = "folder" };
        _subfolder = new ContainerInfo { Name = "subfolder" };
        _connection = PersonalLoginsSandbox.Connection("server", "Host.example");
        _root.AddChild(_folder);
        _folder.AddChild(_subfolder);
        _subfolder.AddChild(_connection);
    }

    [TearDown]
    public void TearDown()
    {
        _user.Dispose();
        Runtime.MessageCollector.ClearMessages();
    }

    [Test]
    public void AListWithSharedLoginsIsNotTouched()
    {
        _root.PersonalLoginsDatabaseId = null;

        Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.None, null, out SessionLogins logins), Is.True);

        Assert.That(logins, Is.Null);
        Assert.That(PersonalLogins.Apply(_connection, logins), Is.SameAs(_connection));
        Assert.That(_user.Questions, Is.Empty);
        // Such as a connection from Quick Connect, which is in no list.
        Assert.That(PersonalLogins.DatabaseOf(new ConnectionInfo()), Is.Null);
    }

    [Test]
    public void TheFirstConnectionAsksAndTheTreeDoesNotGetTheAnswer()
    {
        _connection.Username = "shared name";
        Type("me", "my password", remember: false);

        ConnectionInfo session = Open(_connection, out _);

        Assert.That((session.Username, session.Domain, session.Password, session.Hostname), Is.EqualTo(("me", "MY", "my password", "Host.example")));
        Assert.That(_connection.Username, Is.EqualTo("shared name"));
        Assert.That(_connection.Password, Is.Null.Or.Empty);
        Assert.That(_user.Questions.Single().Suggested.Username, Is.EqualTo("shared name"));
        Assert.That(_user.Questions.Single().Text, Does.Contain("server").And.Contain("host.example:22"));

        Open(_connection, out _);
        Assert.That(_user.Questions, Has.Count.EqualTo(2), "Nothing was remembered.");
    }

    [Test]
    public void ARememberedLoginIsNotAskedForAgain()
    {
        Type("me", "my password", remember: true);
        Open(_connection, out _);
        _user.Typed = null;
        _connection.Name = "renamed";

        Assert.That(Open(_connection, out SessionLogins logins).Password, Is.EqualTo("my password"));
        Assert.That(logins.Server.IsRemembered, Is.True);
        Assert.That(_user.Questions, Has.Count.EqualTo(1));

        PersonalLogins.Forget(_connection);
        Assert.That(PersonalLogins.IsRememberedFor(_connection), Is.False);
        Assert.That(Resolve(_connection, out _), Is.False);
    }

    [Test]
    public void AnotherDatabaseHasOtherLogins()
    {
        Type("me", "my password", remember: true);
        Open(_connection, out _);
        _user.Typed = null;

        _root.PersonalLoginsDatabaseId = "other";

        Assert.That(Resolve(_connection, out _), Is.False);
    }

    [Test]
    public void CancelEndsTheConnection()
    {
        Assert.That(Resolve(_connection, out SessionLogins logins), Is.False);
        Assert.That(logins, Is.Null);
    }

    [Test]
    public void TheNearestFolderWins()
    {
        ConnectionInfo inFolder = PersonalLoginsSandbox.Connection("other", "other.example");
        ConnectionInfo atTheTop = PersonalLoginsSandbox.Connection("top", "top.example");
        _folder.AddChild(inFolder);
        _root.AddChild(atTheTop);
        Edit(_root, "root user");
        Edit(_folder, "folder user");
        Edit(_subfolder, "subfolder user");
        _user.Typed = null;

        Assert.That(new[] { _connection, inFolder, atTheTop }.Select(connection => Open(connection, out _).Username),
                    Is.EqualTo(new[] { "subfolder user", "folder user", "root user" }));

        Edit(_connection, "own user");
        Assert.That(Open(_connection, out _).Username, Is.EqualTo("own user"));
        PersonalLogins.Forget(_connection);
        PersonalLogins.Forget(_subfolder);
        Assert.That(Open(_connection, out _).Username, Is.EqualTo("folder user"));
        Assert.That(_user.Confirmations, Is.Empty);
    }

    [Test]
    public void AChangedServerIsAskedAboutBeforeTheLoginGoesThere([Values] bool fromFolder)
    {
        Edit(fromFolder ? _folder : _connection, "me");
        _connection.Hostname = "elsewhere.example";

        Assert.That(Resolve(_connection, out _), Is.False);
        Assert.That(_user.Confirmations.Single(), Is.EqualTo(@"server|elsewhere.example:22|MY\me"));

        _user.Confirmed = DestinationAnswer.OtherLogin;
        Type("someone else", "", remember: false);
        Assert.That(Open(_connection, out _).Username, Is.EqualTo("someone else"));

        _user.Confirmed = DestinationAnswer.Send;
        Assert.That(Open(_connection, out _).Username, Is.EqualTo("me"));
        Assert.That(Open(_connection, out _).Username, Is.EqualTo("me"));
        Assert.That(_user.Confirmations, Has.Count.EqualTo(3), "The answer is remembered for the server.");
    }

    [Test]
    public void AnotherPortOrGatewayIsAnotherServer()
    {
        _connection.Protocol = ProtocolType.RDP;
        _connection.SetDefaultPort();
        Edit(_connection, "me");

        _connection.Port++;
        Assert.That(Resolve(_connection, out _), Is.False);
        _connection.Port--;
        Assert.That(Resolve(_connection, out _), Is.True);

        // The gateway gets the login of the connection.
        _connection.RDGatewayUsageMethod = RDGatewayUsageMethod.Always;
        _connection.RDGatewayUseConnectionCredentials = RDGatewayUseConnectionCredentials.Yes;
        _connection.RDGatewayHostname = "gate.example";
        Assert.That(Resolve(_connection, out _), Is.False);
        Assert.That(_user.Confirmations.Last(), Does.Contain("gate.example > host.example:3389"));
    }

    [Test]
    public void AConnectionThatSomeoneAddsToAFolderIsAskedAbout()
    {
        Edit(_folder, "me");
        ConnectionInfo added = PersonalLoginsSandbox.Connection("added", "new.example");
        _folder.AddChild(added);

        Assert.That(Resolve(added, out _), Is.False);
        Assert.That(_user.Confirmations.Single(), Does.StartWith("added|new.example:22|"));
    }

    [Test]
    public void TheSameSessionIsOpenedAgainWithoutAQuestionButNotOnAnotherServer()
    {
        Type("me", "typed once", remember: false);
        Open(_connection, out SessionLogins earlier);
        _user.Typed = null;

        Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.None, earlier, out SessionLogins again), Is.True);
        Assert.That(PersonalLogins.Apply(_connection, again).Password, Is.EqualTo("typed once"));

        _connection.Hostname = "elsewhere.example";
        Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.None, earlier, out _), Is.False);
        Assert.That(_user.Questions, Has.Count.EqualTo(2));
    }

    // The remembered login may have been changed since the session was opened.
    [Test]
    public void OpeningASessionAgainUsesTheLoginThatIsRememberedNow()
    {
        Edit(_connection, "old");
        Open(_connection, out SessionLogins earlier);
        Edit(_connection, "new");

        Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.None, earlier, out SessionLogins again), Is.True);
        Assert.That(again.Server.Login.Username, Is.EqualTo("new"));
    }

    [Test]
    public void TheGatewayHasALoginOfItsOwn()
    {
        _connection.Protocol = ProtocolType.RDP;
        _connection.SetDefaultPort();
        _connection.RDGatewayUsageMethod = RDGatewayUsageMethod.Always;
        _connection.RDGatewayUseConnectionCredentials = RDGatewayUseConnectionCredentials.No;
        _connection.RDGatewayHostname = "gate.example";
        Edit(_folder, "gateway user", PersonalLoginKind.Gateway);
        Edit(_folder, "server user");
        _user.Typed = null;

        ConnectionInfo session = Open(_connection, out _);

        Assert.That((session.Username, session.RDGatewayUsername, session.RDGatewayPassword), Is.EqualTo(("server user", "gateway user", "password of gateway user")));

        // Another gateway must not get it.
        _connection.RDGatewayHostname = "other-gate.example";
        Assert.That(Resolve(_connection, out _), Is.False);
        Assert.That(_user.Confirmations.Single(), Does.Contain("other-gate.example"));
    }

    [Test]
    public void TheTunnelHasALoginOfItsOwn()
    {
        ConnectionInfo tunnel = PersonalLoginsSandbox.Connection("jump", "jump.example");
        _root.AddChild(tunnel);
        Edit(tunnel, "tunnel user");
        Type("server user", "secret", remember: false);

        Assert.That(PersonalLogins.Resolve(_connection, tunnel, ConnectionInfo.Force.None, null, out SessionLogins logins), Is.True);

        Assert.That(PersonalLogins.Apply(tunnel, logins.Tunnel).Username, Is.EqualTo("tunnel user"));
        Assert.That(PersonalLogins.Apply(_connection, logins).Username, Is.EqualTo("server user"));
        Assert.That(_user.Questions.Last().Text, Does.Contain("jump.example:22 > host.example:22"));
    }

    [TestCase(ExternalCredentialProvider.VaultOpenbao)]
    [TestCase(ExternalCredentialProvider.OnePassword)]
    [TestCase(ExternalCredentialProvider.DelineaSecretServer)]
    [TestCase(ExternalCredentialProvider.ClickstudiosPasswordState)]
    public void APasswordVaultComesFirst(ExternalCredentialProvider provider)
    {
        Edit(_folder, "me");
        _connection.ExternalCredentialProvider = provider;
        _connection.Username = "name in the vault";

        Assert.That(Resolve(_connection, out SessionLogins logins), Is.True);

        Assert.That(PersonalLogins.Apply(_connection, logins), Is.SameAs(_connection));
        Assert.That(PersonalLogins.IsLocked(_connection, nameof(ConnectionInfo.Username)), Is.False);
        Assert.That(PersonalLogins.IsLocked(_connection, nameof(ConnectionInfo.Password)), Is.True);
    }

    [Test]
    public void NothingIsAskedWithoutCredentialsOrForProtocolsThatNeedNone()
    {
        Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.NoCredentials, null, out _), Is.True);
        foreach (ProtocolType protocol in new[] { ProtocolType.HTTPS, ProtocolType.Telnet, ProtocolType.RAW, ProtocolType.IntApp, ProtocolType.WSL })
        {
            _connection.Protocol = protocol;
            Assert.That(Resolve(_connection, out SessionLogins logins), Is.True, protocol.ToString());
            Assert.That(logins, Is.Null, protocol.ToString());
        }

        // The ticket of the Windows account is used instead.
        _connection.Protocol = ProtocolType.RDP;
        _connection.UseRCG = true;
        Assert.That(Resolve(_connection, out _), Is.True);
        _connection.UseRCG = false;
        _connection.UseEntraSso = true;
        Assert.That(Resolve(_connection, out _), Is.True);
        Assert.That(_user.Questions, Is.Empty);
    }

    [Test]
    public void ToolsAndPluginsGetTheRememberedLoginButNeverAsk()
    {
        Assert.That(PersonalLogins.WithRememberedLogin(_connection), Is.SameAs(_connection));
        Edit(_folder, "me");
        _user.Questions.Clear();

        Assert.That(PersonalLogins.WithRememberedLogin(_connection).Password, Is.EqualTo("password of me"));
        Assert.That(new ExternalToolArgumentParser(PersonalLogins.WithRememberedLogin(_connection)).ParseArguments("%USERNAME%"), Is.EqualTo("me"));
        Assert.That(new PluginConnectionAdapter(_connection).Username, Is.EqualTo("me"));
        Assert.That(new PluginConnectionAdapter(_connection).Password, Is.EqualTo("password of me"));

        _connection.Hostname = "elsewhere.example";
        Assert.That(PersonalLogins.WithRememberedLogin(_connection), Is.SameAs(_connection));
        Assert.That(_user.Questions, Is.Empty);
        Assert.That(_user.Confirmations, Is.Empty);
    }

    [Test]
    public void AnotherLoginIsOnlyForTheSession([Values] bool hasPersonalLogins, [Values] ExternalCredentialProvider provider)
    {
        if (!hasPersonalLogins) _root.PersonalLoginsDatabaseId = null;
        else Edit(_connection, "remembered");
        _connection.ExternalCredentialProvider = provider;
        _connection.UserViaAPI = "secret";
        _connection.Username = "saved";
        _connection.Password = "saved password";
        _user.Questions.Clear();
        Type("other", "other password", remember: true);

        SessionLogins typed = PersonalLogins.AskOnlyForSession(_connection);
        Assert.That(_user.Questions.Single().CanRemember, Is.False);
        Assert.That(_user.Questions.Single().Suggested.Username, Is.Empty);
        _user.Typed = null;

        // The second time as the tab does when it connects again.
        for (int i = 0; i < 2; i++)
        {
            Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.None, typed, out typed), Is.True);
            ConnectionInfo session = PersonalLogins.Apply(_connection, typed);
            Assert.That((session.Username, session.Domain, session.Password), Is.EqualTo(("other", "MY", "other password")));
            Assert.That(session.ExternalCredentialProvider, Is.EqualTo(ExternalCredentialProvider.None));
        }

        Assert.That((_connection.Username, _connection.Password, _connection.ExternalCredentialProvider), Is.EqualTo(("saved", "saved password", provider)));
        Assert.That(_user.Questions, Has.Count.EqualTo(1));
        if (hasPersonalLogins)
        {
            _connection.ExternalCredentialProvider = ExternalCredentialProvider.None;
            Assert.That(Open(_connection, out _).Username, Is.EqualTo("remembered"));
        }
        else
        {
            Assert.That(System.IO.File.Exists(_user.File), Is.False);
        }
    }

    [Test]
    public void AnotherLoginIsAskedForAgainIfTheConnectionLeadsElsewhere()
    {
        _root.PersonalLoginsDatabaseId = null;
        Type("other", "other password", remember: false);
        SessionLogins typed = PersonalLogins.AskOnlyForSession(_connection);
        _connection.Hostname = "elsewhere.example";
        _user.Typed = null;

        Assert.That(PersonalLogins.Resolve(_connection, null, ConnectionInfo.Force.None, typed, out _), Is.False);
        Assert.That(_user.Questions.Last().Text, Does.Contain("elsewhere.example:22"));
        Assert.That(PersonalLogins.AskOnlyForSession(_connection), Is.Null);
    }

    [Test]
    public void OnlyAConnectionThatSendsALoginCanHaveAnotherOne()
    {
        Assert.That(PersonalLogins.CanUseOtherLogin(_connection), Is.True);
        Assert.That(PersonalLogins.CanUseOtherLogin(null), Is.False);
        Assert.That(PersonalLogins.CanUseOtherLogin(_folder), Is.False);
        Assert.That(PersonalLogins.CanUseOtherLogin(new PuttySessionInfo()), Is.False);
        _connection.Protocol = ProtocolType.Telnet;
        Assert.That(PersonalLogins.CanUseOtherLogin(_connection), Is.False);
    }

    [Test]
    public void LoginsOfDeletedConnectionsAreForgotten()
    {
        Edit(_connection, "me");
        Edit(_folder, "me");
        Edit(_root, "me");
        _subfolder.RemoveChild(_connection);

        PersonalLogins.ForgetMissing(_root);

        Assert.That(PersonalLogins.IsRememberedFor(_folder), Is.True);
        Assert.That(PersonalLogins.IsRememberedFor(_root), Is.True);
        _subfolder.AddChild(_connection);
        Assert.That(PersonalLogins.IsRememberedFor(_connection), Is.False);

        _root.RemoveChild(_folder);
        PersonalLogins.ForgetMissing(_root);
        _root.AddChild(_folder);
        Assert.That(PersonalLogins.IsRememberedFor(_folder), Is.True, "An empty list deletes nothing.");
    }

    private bool Resolve(ConnectionInfo connection, out SessionLogins logins) =>
        PersonalLogins.Resolve(connection, null, ConnectionInfo.Force.None, null, out logins);

    private ConnectionInfo Open(ConnectionInfo connection, out SessionLogins logins)
    {
        Assert.That(Resolve(connection, out logins), Is.True);
        return PersonalLogins.Apply(connection, logins);
    }

    private void Type(string username, string password, bool remember) =>
        _user.Typed = new LoginAnswer(new PersonalLogin(username, "MY", password), remember);

    private void Edit(ConnectionInfo node, string username, PersonalLoginKind kind = PersonalLoginKind.Server)
    {
        LoginAnswer typed = _user.Typed;
        Type(username, "password of " + username, false);
        PersonalLogins.Edit(node, kind);
        _user.Typed = typed;
    }
}
