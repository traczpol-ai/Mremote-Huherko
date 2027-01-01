using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection;

[NonParallelizable]
public class ReopenAttemptTests
{
    [SetUp]
    public void SetUp() => Runtime.MessageCollector.ClearMessages();

    [TearDown]
    public void TearDown() => Runtime.MessageCollector.ClearMessages();

    [TestCase("connected", ReopenResult.Connected)]
    [TestCase("disconnected", ReopenResult.NotConnected)]
    [TestCase("closed", ReopenResult.NotConnected)]
    [TestCase("error", ReopenResult.NotConnected)]
    public async Task TheProtocolDecidesHowItEnds(string happens, ReopenResult expected)
    {
        ReopenAttempt attempt = new(new ReopenRequest());
        FakeProtocol protocol = new();
        attempt.Watch(protocol);
        attempt.ConnectingHasStarted();
        attempt.OpeningHasEnded();
        // It goes on after this one.
        protocol.Raise("error", 0);
        Assert.That(attempt.Result.IsCompleted, Is.False);

        protocol.Raise(happens, 5);
        protocol.Raise("closed", 0);

        Assert.That(await attempt.Result, Is.EqualTo(expected));
    }

    [Test]
    public async Task ItEndsIfTheProtocolNeverStarts()
    {
        ReopenAttempt attempt = new(new ReopenRequest());
        attempt.OpeningHasEnded();
        Assert.That(await attempt.Result, Is.EqualTo(ReopenResult.NotConnected));
    }

    [Test]
    public async Task TheTimeForAnAnswerDoesNotCount()
    {
        TaskCompletionSource<bool> ready = new();
        ReopenAttempt attempt = new(new ReopenRequest(WhenReady: () => ready.Task));
        Task<bool> waiting = attempt.IsReadyAsync();
        TimeSpan before = attempt.Elapsed;
        await Task.Delay(100);
        Assert.That(attempt.Elapsed, Is.EqualTo(before));

        ready.SetResult(true);
        Assert.That(await waiting, Is.True);
        await Task.Delay(50);
        Assert.That(attempt.Elapsed, Is.GreaterThan(before));
    }

    [Test]
    public async Task AConnectionWithoutAServerDoesNotKeepTheOthersWaiting()
    {
        ConnectionInfo connection = new() { Name = "test", Protocol = ProtocolType.RDP };
        Assert.That(await new ConnectionInitiator().ReopenConnectionAsync(connection, new ReopenRequest()), Is.EqualTo(ReopenResult.NotConnected));
    }

    [Test]
    public async Task AClosingProgramOpensNothing()
    {
        ConnectionInfo connection = new() { Name = "test", Hostname = "192.0.2.1", Protocol = ProtocolType.RDP };
        ReopenRequest request = new(WhenReady: () => Task.FromResult(false));
        Assert.That(await new ConnectionInitiator().ReopenConnectionAsync(connection, request), Is.EqualTo(ReopenResult.NotConnected));
        Assert.That(connection.OpenConnections, Is.Empty);
    }

    [Test]
    public async Task ALoginIsAskedForOnlyIfThatIsAllowed()
    {
        using PersonalLoginsSandbox user = new();
        RootNodeInfo root = PersonalLoginsSandbox.Root();
        ConnectionInfo connection = PersonalLoginsSandbox.Connection("server");
        root.AddChild(connection);
        user.Typed = null;

        Assert.That(await new ConnectionInitiator().ReopenConnectionAsync(connection, new ReopenRequest(MayAsk: false)), Is.EqualTo(ReopenResult.NeedsAnswer));
        Assert.That(user.Questions, Is.Empty);
        Assert.That(await new ConnectionInitiator().ReopenConnectionAsync(connection, new ReopenRequest()), Is.EqualTo(ReopenResult.Cancelled));
        Assert.That(user.Questions.Count(), Is.EqualTo(1));
    }

    [Test]
    public void ARememberedLoginNeedsNoAnswerUntilTheServerChanges()
    {
        using PersonalLoginsSandbox user = new();
        RootNodeInfo root = PersonalLoginsSandbox.Root();
        ConnectionInfo connection = PersonalLoginsSandbox.Connection("server");
        ConnectionInfo tunnel = PersonalLoginsSandbox.Connection("tunnel");
        root.AddChild(connection);
        root.AddChild(tunnel);
        Assert.That(PersonalLogins.NeedsAnswer(connection, null), Is.True);

        user.Typed = new LoginAnswer(new PersonalLogin("me", "", "secret"), true);
        PersonalLogins.Resolve(connection, null, ConnectionInfo.Force.None, null, out _);
        Assert.That(PersonalLogins.NeedsAnswer(connection, null), Is.False);
        Assert.That(PersonalLogins.NeedsAnswer(connection, tunnel), Is.True);

        connection.Hostname = "elsewhere.example";
        Assert.That(PersonalLogins.NeedsAnswer(connection, null), Is.True);
    }

    private sealed class FakeProtocol : ProtocolBase
    {
        public void Raise(string name, int code)
        {
            switch (name)
            {
                case "connected": Event_Connected(this); break;
                case "disconnected": Event_Disconnected(this, "", code); break;
                case "closed": Event_Closed(this); break;
                case "error": Event_ErrorOccured(this, "", code); break;
            }
        }
    }
}
