using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>
/// The transfer service used by the plugin, with real SSH.NET SCP and SFTP clients, against a fake
/// SSH server on the loopback interface which records whether a client authenticated.
/// By default the server refuses the password, so an accepted host key ends in
/// <see cref="SshAuthenticationException"/>.
/// </summary>
[TestFixture]
public class SshTransferHostKeyTests
{
    private FakeHostKey _keyA;
    private FakeHostKey _keyB;
    private FakeHostKey _keyC;
    private FakeSshServer _server;
    private TemporaryDirectory _directory;
    private KnownHostsFileStore _store;
    private HostEndpoint _endpoint;
    private ConcurrentQueue<string> _log;
    private string _sourceFile;

    [OneTimeSetUp]
    public void CreateKeys()
    {
        _keyA = FakeHostKey.CreateEd25519();
        _keyB = FakeHostKey.CreateEd25519();
        _keyC = FakeHostKey.CreateEd25519();
    }

    [SetUp]
    public void SetUp()
    {
        _server = new FakeSshServer(_keyA);
        _directory = new TemporaryDirectory();
        _store = new KnownHostsFileStore(_directory.File(KnownHostsFileStore.DefaultFileName));
        _endpoint = TestData.Endpoint("127.0.0.1", _server.Port);
        _log = new ConcurrentQueue<string>();
        _sourceFile = _directory.File("synthetic.bin");
        File.WriteAllBytes(_sourceFile, new byte[] { 1, 2, 3, 4 });
    }

    [TearDown]
    public void TearDown()
    {
        _server.Dispose();
        _directory.Dispose();
    }

    [Test]
    public void WithoutAHostKeyHandlerSshNetSendsThePasswordToAnyServer([Values(false, true)] bool useSftp)
    {
        // The behaviour which made the plugin vulnerable before host keys were verified.
        using BaseClient client = useSftp
            ? new SftpClient("127.0.0.1", _server.Port, Synthetic.User, Synthetic.Password)
            : new ScpClient("127.0.0.1", _server.Port, Synthetic.User, Synthetic.Password);

        Assert.Throws<SshAuthenticationException>(() => client.Connect());

        Assert.That(_server.CompletedConnections().Single().ReceivedPassword(Synthetic.Password), Is.True);
    }

    [Test]
    public void RejectedNewKeyEndsBeforeAuthenticationAndTransfer([Values(false, true)] bool useSftp)
    {
        RecordingPrompt prompt = new(HostKeyDecision.Reject);
        using SecureTransferService service = Service(useSftp, _store, prompt);

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.Multiple(() =>
        {
            Assert.That(error.Failure, Is.EqualTo(HostKeyFailure.RejectedByUser));
            Assert.That(prompt.Requests.Single().IsChanged, Is.False);
            Assert.That(prompt.Requests.Single().PresentedKey, Is.EqualTo(TestData.Key(_keyA.Blob)));
            Assert.That(prompt.Requests.Single().Endpoint, Is.EqualTo(_endpoint));
            Assert.That(_store.Find(_endpoint), Is.Null);
            Assert.That(service.ScpClient, Is.Null);
            Assert.That(service.SftpClient, Is.Null);
            Assert.Throws<InvalidOperationException>(() => service.Upload((_, _) => { }, _ => { }, CancellationToken.None));
        });
        AssertNothingWasSent(1);
    }

    [Test]
    public void NewKeyIsSavedOnlyAfterConsentAndPasswordFollows([Values(false, true)] bool useSftp)
    {
        bool authenticatedBeforeConsent = true;
        bool savedBeforeConsent = true;
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        prompt.Answer = _ =>
        {
            authenticatedBeforeConsent = _server.SawAuthentication;
            savedBeforeConsent = _store.Find(_endpoint) is not null;
            return HostKeyDecision.Trust;
        };
        using SecureTransferService service = Service(useSftp, _store, prompt);

        // The key is accepted; the server then refuses the password, as for a wrong password.
        Assert.Throws<SshAuthenticationException>(() => service.Connect());

        IReadOnlyList<FakeSshConnection> connections = _server.CompletedConnections();
        Assert.Multiple(() =>
        {
            Assert.That(authenticatedBeforeConsent, Is.False);
            Assert.That(savedBeforeConsent, Is.False);
            Assert.That(_store.Find(_endpoint), Is.EqualTo(TestData.Key(_keyA.Blob)));
            Assert.That(connections, Has.Count.EqualTo(2));
            Assert.That(connections[0].ClientSentNewKeys, Is.False);
            Assert.That(connections[0].AuthenticationRequests, Is.Zero);
            Assert.That(connections[1].ReceivedPassword(Synthetic.Password), Is.True);
        });
    }

    [Test]
    public void SavedKeyIsUsedWithoutAQuestion([Values(false, true)] bool useSftp)
    {
        _store.Add(_endpoint, TestData.Key(_keyA.Blob));
        RecordingPrompt prompt = new(HostKeyDecision.NoInteractiveUi);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            using SecureTransferService service = Service(useSftp, _store, prompt);
            Assert.Throws<SshAuthenticationException>(() => service.Connect());
        }

        IReadOnlyList<FakeSshConnection> connections = _server.CompletedConnections();
        Assert.Multiple(() =>
        {
            Assert.That(prompt.Requests, Is.Empty);
            Assert.That(connections, Has.Count.EqualTo(2));
            Assert.That(connections.All(connection => connection.ReceivedPassword(Synthetic.Password)), Is.True);
        });
    }

    [Test]
    public void ScpConnectsWithASavedKey()
    {
        _server.AcceptPassword = true;
        _store.Add(_endpoint, TestData.Key(_keyA.Blob));

        using (SecureTransferService service = Service(false, _store, new RecordingPrompt(HostKeyDecision.Reject)))
        {
            service.Connect();
            Assert.That(service.ScpClient.IsConnected, Is.True);
        }

        Assert.That(_server.CompletedConnections().Single().ReceivedPassword(Synthetic.Password), Is.True);
    }

    [Test]
    public void ChangedKeyIsRejectedAndTheSavedKeyKept([Values(false, true)] bool useSftp)
    {
        _store.Add(_endpoint, TestData.Key(_keyA.Blob));
        _server.HostKey = _keyB;
        RecordingPrompt prompt = new(HostKeyDecision.Reject);
        using SecureTransferService service = Service(useSftp, _store, prompt);

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        HostPublicKey saved = TestData.Key(_keyA.Blob);
        HostPublicKey presented = TestData.Key(_keyB.Blob);
        Assert.Multiple(() =>
        {
            Assert.That(prompt.Requests.Single().IsChanged, Is.True);
            Assert.That(prompt.Requests.Single().KnownKey, Is.EqualTo(saved));
            Assert.That(prompt.Requests.Single().PresentedKey, Is.EqualTo(presented));
            Assert.That(error.Message, Does.Contain(saved.Fingerprint).And.Contain(presented.Fingerprint).And.Contain("CHANGED"));
            Assert.That(_store.Find(_endpoint), Is.EqualTo(saved));
            Assert.Throws<InvalidOperationException>(() => service.Upload((_, _) => { }, _ => { }, CancellationToken.None));
        });
        AssertNothingWasSent(1);
    }

    [Test]
    public void KeyRotationBetweenTwoTransfersIsDetected([Values(false, true)] bool useSftp)
    {
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        using (SecureTransferService service = Service(useSftp, _store, prompt))
        {
            Assert.Throws<SshAuthenticationException>(() => service.Connect());
        }

        _server.HostKey = _keyB;
        prompt.Answer = _ => HostKeyDecision.Reject;
        using (SecureTransferService service = Service(useSftp, _store, prompt))
        {
            Assert.Throws<HostKeyVerificationException>(() => service.Connect());
        }

        IReadOnlyList<FakeSshConnection> connections = _server.CompletedConnections();
        Assert.Multiple(() =>
        {
            Assert.That(prompt.Requests, Has.Count.EqualTo(2));
            Assert.That(prompt.Requests[1].IsChanged, Is.True);
            Assert.That(connections, Has.Count.EqualTo(3));
            Assert.That(connections[2].ClientSentNewKeys, Is.False);
            Assert.That(connections[2].AuthenticationRequests, Is.Zero);
            Assert.That(_store.Find(_endpoint), Is.EqualTo(TestData.Key(_keyA.Blob)));
        });
    }

    [Test]
    public void ConfirmedChangedKeyReplacesTheSavedKey([Values(false, true)] bool useSftp)
    {
        _store.Add(_endpoint, TestData.Key(_keyA.Blob));
        _server.HostKey = _keyB;
        using SecureTransferService service = Service(useSftp, _store, new RecordingPrompt(HostKeyDecision.Trust));

        Assert.Throws<SshAuthenticationException>(() => service.Connect());

        IReadOnlyList<FakeSshConnection> connections = _server.CompletedConnections();
        Assert.Multiple(() =>
        {
            Assert.That(_store.Find(_endpoint), Is.EqualTo(TestData.Key(_keyB.Blob)));
            Assert.That(connections[0].AuthenticationRequests, Is.Zero);
            Assert.That(connections[1].ReceivedPassword(Synthetic.Password), Is.True);
        });
    }

    [Test]
    public void ChangedAlgorithmIsRejected()
    {
        _store.Add(_endpoint, TestData.Key(_keyA.Blob));
        _server.HostKey = FakeHostKey.CreateRsa();
        RecordingPrompt prompt = new(HostKeyDecision.Reject);
        using SecureTransferService service = Service(true, _store, prompt);

        Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.Multiple(() =>
        {
            Assert.That(prompt.Requests.Single().IsChanged, Is.True);
            Assert.That(prompt.Requests.Single().PresentedKey.KeyType, Is.EqualTo("ssh-rsa"));
            Assert.That(_store.Find(_endpoint), Is.EqualTo(TestData.Key(_keyA.Blob)));
        });
        AssertNothingWasSent(1);
    }

    [TestCase("ed25519", "ssh-ed25519")]
    [TestCase("ecdsa", "ecdsa-sha2-nistp256")]
    [TestCase("rsa", "ssh-rsa")]
    public void KeyOfEverySupportedTypeIsSavedAndMatched(string type, string keyType)
    {
        FakeHostKey key = type == "rsa" ? FakeHostKey.CreateRsa() : type == "ecdsa" ? FakeHostKey.CreateEcdsa() : FakeHostKey.CreateEd25519();
        _server.HostKey = key;
        RecordingPrompt prompt = new(HostKeyDecision.Trust);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            using SecureTransferService service = Service(true, _store, prompt);
            Assert.Throws<SshAuthenticationException>(() => service.Connect());
        }

        Assert.Multiple(() =>
        {
            Assert.That(prompt.Requests, Has.Count.EqualTo(1));
            Assert.That(_store.Find(_endpoint).KeyType, Is.EqualTo(keyType));
            Assert.That(_store.Find(_endpoint), Is.EqualTo(TestData.Key(key.Blob)));
            Assert.That(_server.CompletedConnections(), Has.Count.EqualTo(3));
        });
    }

    [Test]
    public void WithoutAnInteractiveUiAnUntrustedKeyIsRejected([Values(false, true)] bool useSftp, [Values(false, true)] bool changed)
    {
        if (changed)
        {
            _store.Add(_endpoint, TestData.Key(_keyB.Blob));
        }

        using SecureTransferService service = Service(useSftp, _store, new RecordingPrompt(HostKeyDecision.NoInteractiveUi));

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.Multiple(() =>
        {
            Assert.That(error.Failure, Is.EqualTo(HostKeyFailure.NoInteractiveUi));
            Assert.That(error.Message, Does.Contain("127.0.0.1").And.Contain(_server.Port.ToString()));
            Assert.That(error.Message, Does.Contain("ssh-ed25519").And.Contain(TestData.Key(_keyA.Blob).Fingerprint));
            Assert.That(_store.Find(_endpoint), Is.EqualTo(changed ? TestData.Key(_keyB.Blob) : null));
        });
        AssertNothingWasSent(1);
    }

    [Test]
    public void DifferentKeyAfterConfirmationIsRejected([Values(false, true)] bool useSftp)
    {
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        prompt.Answer = _ =>
        {
            _server.HostKey = _keyC;
            return HostKeyDecision.Trust;
        };
        using SecureTransferService service = Service(useSftp, _store, prompt);

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.Multiple(() =>
        {
            Assert.That(error.Failure, Is.EqualTo(HostKeyFailure.KeyDiffersAfterConfirmation));
            Assert.That(prompt.Requests, Has.Count.EqualTo(1));
            Assert.That(_store.Find(_endpoint), Is.EqualTo(TestData.Key(_keyA.Blob)), "only the confirmed key is saved");
        });
        AssertNothingWasSent(2);
    }

    [Test]
    public void KeyWhichCannotBeSavedIsNotTrusted([Values(false, true)] bool useSftp)
    {
        MemoryHostKeyStore store = new() { FailWrites = true };
        using SecureTransferService service = Service(useSftp, store, new RecordingPrompt(HostKeyDecision.Trust));

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.That(error.Failure, Is.EqualTo(HostKeyFailure.SaveFailed));
        AssertNothingWasSent(1);
    }

    [Test]
    public void UnwritableKnownHostsFileMeansNoTrust()
    {
        string file = _directory.File("a-file");
        File.WriteAllText(file, "x");
        KnownHostsFileStore store = new(Path.Combine(file, KnownHostsFileStore.DefaultFileName));
        using SecureTransferService service = Service(false, store, new RecordingPrompt(HostKeyDecision.Trust));

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.That(error.Failure, Is.EqualTo(HostKeyFailure.SaveFailed));
        AssertNothingWasSent(1);
    }

    [Test]
    public void UnusableStoreStopsBeforeAnyConnection([Values(false, true)] bool useSftp)
    {
        File.WriteAllText(_store.FilePath, "damaged");
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        using SecureTransferService service = Service(useSftp, _store, prompt);

        HostKeyVerificationException error = Assert.Throws<HostKeyVerificationException>(() => service.Connect());

        Assert.Multiple(() =>
        {
            Assert.That(error.Failure, Is.EqualTo(HostKeyFailure.StoreError));
            Assert.That(prompt.Requests, Is.Empty);
            Assert.That(File.ReadAllText(_store.FilePath), Is.EqualTo("damaged"));
        });

        // Give a wrongly opened connection the chance to show up.
        Thread.Sleep(200);
        Assert.That(_server.CompletedConnections(), Is.Empty);
    }

    [Test]
    public void CancelledTransferDoesNotConnect([Values(false, true)] bool useSftp)
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        using SecureTransferService service = Service(useSftp, _store, new RecordingPrompt(HostKeyDecision.Trust));

        Assert.Catch<OperationCanceledException>(() => service.Connect(cancellation.Token));

        Thread.Sleep(200);
        Assert.That(_server.CompletedConnections(), Is.Empty);
    }

    [Test]
    public void CancellationDuringTheQuestionSavesAndSendsNothing([Values(false, true)] bool useSftp)
    {
        using CancellationTokenSource cancellation = new();
        RecordingPrompt prompt = new(HostKeyDecision.Trust);
        prompt.Answer = _ =>
        {
            cancellation.Cancel();
            return HostKeyDecision.Trust;
        };
        SecureTransferService service = Service(useSftp, _store, prompt);

        Assert.Catch<OperationCanceledException>(() => service.Connect(cancellation.Token));
        service.Dispose();
        service.Dispose();

        Assert.That(_store.Find(_endpoint), Is.Null);
        AssertNothingWasSent(1);
    }

    [Test]
    public async Task ParallelAttemptsAskOnlyOnce()
    {
        RecordingPrompt prompt = new(HostKeyDecision.Trust);

        Exception[] results = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Task.Run(() =>
        {
            using SecureTransferService service = Service(index % 2 == 1, _store, prompt);
            try
            {
                service.Connect();
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        })));

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.All.InstanceOf<SshAuthenticationException>());
            Assert.That(prompt.Requests, Has.Count.EqualTo(1));
            Assert.That(File.ReadAllLines(_store.FilePath), Has.Length.EqualTo(2));
        });
    }

    [Test]
    public void MessagesLogsAndStoreHoldNoCredentials([Values(false, true)] bool useSftp)
    {
        List<string> texts = [];
        RecordingPrompt prompt = new(HostKeyDecision.Reject);
        texts.Add(Failure(useSftp, prompt));
        prompt.Answer = _ => HostKeyDecision.Trust;
        texts.Add(Failure(useSftp, prompt));
        _server.HostKey = _keyB;
        prompt.Answer = _ => HostKeyDecision.NoInteractiveUi;
        texts.Add(Failure(useSftp, prompt));
        texts.Add(File.ReadAllText(_store.FilePath));
        texts.AddRange(_log);

        Assert.Multiple(() =>
        {
            Assert.That(_log, Is.Not.Empty);
            Assert.That(texts.Any(text => text.Contains(Synthetic.Password, StringComparison.Ordinal)), Is.False);
            Assert.That(texts.Any(text => text.Contains(Synthetic.User, StringComparison.Ordinal)), Is.False);
        });
    }

    private string Failure(bool useSftp, IHostKeyPrompt prompt)
    {
        using SecureTransferService service = Service(useSftp, _store, prompt);
        return Assert.Catch(() => service.Connect()).ToString();
    }

    private SecureTransferService Service(bool useSftp, IHostKeyStore store, IHostKeyPrompt prompt) => new(
        _endpoint,
        new SshLogin(Synthetic.User, Synthetic.Password),
        Logins.Preparer(),
        useSftp ? SshTransferProtocol.Sftp : SshTransferProtocol.Scp,
        _sourceFile,
        "/synthetic/remote.bin",
        new HostKeyConnector(store, prompt, _log.Enqueue));

    private void AssertNothingWasSent(int expectedConnections)
    {
        IReadOnlyList<FakeSshConnection> connections = _server.CompletedConnections();

        Assert.Multiple(() =>
        {
            Assert.That(connections, Has.Count.EqualTo(expectedConnections));
            Assert.That(connections.Any(connection => connection.ClientSentNewKeys), Is.False);
            Assert.That(connections.Sum(connection => connection.AuthenticationRequests), Is.Zero);
            Assert.That(connections.Sum(connection => connection.PasswordCount), Is.Zero);
        });
    }
}
