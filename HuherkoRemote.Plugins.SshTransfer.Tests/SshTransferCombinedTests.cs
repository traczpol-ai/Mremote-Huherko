using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>
/// Host key verification (PR-04) and the SFTP upload lifecycle (PR-NEW-13) together: the production
/// service and session with the real SSH.NET client against the fake SSH server.
/// </summary>
[TestFixture]
public class SshTransferCombinedTests
{
    private const string ConnectFailed = "Synthetic connect failure text.";
    private const string UploadFailed = "Synthetic upload failure text.";

    private FakeHostKey _key;
    private FakeSshServer _server;
    private TemporaryDirectory _directory;
    private KnownHostsFileStore _store;
    private HostEndpoint _endpoint;
    private TemporaryFile _file;
    private RecordingMessages _messages;
    private RecordingView _view;

    [OneTimeSetUp]
    public void CreateKey() => _key = FakeHostKey.CreateEd25519();

    [SetUp]
    public void SetUp()
    {
        _server = new FakeSshServer(_key) { AcceptPassword = true, Sftp = FakeSftpBehaviour.Succeed };
        _directory = new TemporaryDirectory();
        _store = new KnownHostsFileStore(_directory.File(KnownHostsFileStore.DefaultFileName));
        _endpoint = TestData.Endpoint("127.0.0.1", _server.Port);
        _file = new TemporaryFile(300000);
        EventLog log = new();
        _messages = new RecordingMessages(log);
        _view = new RecordingView(log);
    }

    [TearDown]
    public void TearDown()
    {
        _server.Dispose();
        _directory.Dispose();
        _file.Dispose();
    }

    private TransferSession Session(IHostKeyPrompt prompt) => new(
        new SecureTransferService(
            _endpoint,
            new SshLogin(Synthetic.User, Synthetic.Password),
            Logins.Preparer(),
            SshTransferProtocol.Sftp,
            _file.Path,
            "/synthetic/remote.bin",
            new HostKeyConnector(_store, prompt, _ => { })),
        _messages,
        _view,
        ConnectFailed,
        UploadFailed);

    /// <summary>Runs the session as the control does, and fails the test if it does not end.</summary>
    private static void RunToTheEnd(TransferSession session)
    {
        Thread thread = new(() =>
        {
            if (session.Connect())
            {
                session.Run();
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromSeconds(30)), Is.True, "The transfer did not end.");
    }

    [Test]
    public void AConfirmedNewKeyIsFollowedByACompleteUpload()
    {
        byte[] content = File.ReadAllBytes(_file.Path);
        bool authenticatedBeforeConsent = true;
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        prompt.Answer = _ =>
        {
            authenticatedBeforeConsent = _server.SawAuthentication;
            return HostKeyDecision.Trust;
        };
        TransferSession session = Session(prompt);

        RunToTheEnd(session);

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded), string.Join(Environment.NewLine, _messages.All));
        IReadOnlyList<FakeSshConnection> connections = _server.CompletedConnections();
        Assert.Multiple(() =>
        {
            Assert.That(authenticatedBeforeConsent, Is.False);
            Assert.That(prompt.Requests, Has.Count.EqualTo(1));
            Assert.That(connections, Has.Count.EqualTo(2));
            Assert.That(connections[0].AuthenticationRequests, Is.Zero);
            Assert.That(connections[1].Sftp.ReceivedFile, Is.EqualTo(content));
            Assert.That(_messages.Completed, Is.EqualTo(1));
            Assert.That(_messages.Errors, Is.Empty);
            Assert.That(_view.Progress, Is.Ordered);
            Assert.That(_view.Progress.Last(), Is.EqualTo(100));
        });
        _file.AssertReleased();
    }

    [Test]
    public void ARejectedKeyIsAConnectionFailureAndNothingIsSent()
    {
        TransferSession session = Session(new RecordingPrompt(HostKeyDecision.Reject));

        RunToTheEnd(session);

        FakeSshConnection connection = _server.CompletedConnections().Single();
        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TransferState.Failed));
            Assert.That(_messages.Errors.Single().Text, Does.StartWith(ConnectFailed));
            Assert.That(_messages.All.Any(message => message.Text.Contains(UploadFailed)), Is.False);
            Assert.That(_messages.All.Any(message => message.Text.EndsWith(" started.")), Is.False);
            Assert.That(_messages.Completed, Is.Zero);
            Assert.That(connection.ClientSentNewKeys, Is.False);
            Assert.That(connection.AuthenticationRequests, Is.Zero);
            Assert.That(connection.Sftp.ReceivedFile, Is.Empty);
            Assert.That(_view.Progress, Has.All.EqualTo(0));
        });
        _file.AssertReleased();
    }

    [Test]
    public void ACancellationDuringTheQuestionIsNotReportedAsAnError()
    {
        TransferSession session = null;
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        prompt.Answer = _ =>
        {
            session.Cancel();
            return HostKeyDecision.Trust;
        };
        session = Session(prompt);

        RunToTheEnd(session);

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TransferState.Cancelled));
            Assert.That(_messages.All, Is.Empty);
            Assert.That(_store.Find(_endpoint), Is.Null);
            Assert.That(_server.CompletedConnections().Single().AuthenticationRequests, Is.Zero);
        });
        _file.AssertReleased();
    }

    [Test]
    public void AFailedUploadAfterAVerifiedKeyIsAnUploadError(
        [Values(FakeSftpBehaviour.RefuseOpen, FakeSftpBehaviour.FailWrite, FakeSftpBehaviour.FailClose, FakeSftpBehaviour.DropConnectionOnWrite)] FakeSftpBehaviour behaviour)
    {
        _server.Sftp = behaviour;
        _store.Add(_endpoint, TestData.Key(_key.Blob));
        TransferSession session = Session(new RecordingPrompt(HostKeyDecision.Reject));

        RunToTheEnd(session);

        Assert.Multiple(() =>
        {
            Assert.That(session.State, Is.EqualTo(TransferState.Failed), string.Join(Environment.NewLine, _messages.All));
            Assert.That(_messages.Errors.Single().Text, Does.StartWith(UploadFailed));
            Assert.That(_messages.Errors.Single().Text, Does.Not.Contain(Synthetic.Password));
            Assert.That(_messages.Completed, Is.Zero);
            Assert.That(_view.Progress, Has.No.Member(100));
            Assert.That(_view.Progress.Last(), Is.Zero);
        });
        _file.AssertReleased();
    }
}
