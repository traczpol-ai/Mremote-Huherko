using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>The verification policy and its adapter to the SSH.NET event, without a network.</summary>
[TestFixture]
public class HostKeyGateTests
{
    private MemoryHostKeyStore _store;
    private HostEndpoint _server;
    private FakeHostKey _key;
    private FakeHostKey _otherKey;

    [SetUp]
    public void SetUp()
    {
        _store = new MemoryHostKeyStore();
        _server = TestData.Endpoint("server.example.com");
        _key = FakeHostKey.CreateEd25519();
        _otherKey = FakeHostKey.CreateEd25519();
    }

    [Test]
    public void SshNetTrustsEveryKeyByDefault()
    {
        Assert.That(Event(_key).CanTrust, Is.True);
    }

    [Test]
    public void UnknownKeyIsRefused()
    {
        HostKeyGate gate = Gate();
        HostKeyEventArgs e = Event(_key);

        gate.OnHostKeyReceived(this, e);

        Assert.Multiple(() =>
        {
            Assert.That(e.CanTrust, Is.False);
            Assert.That(gate.AcceptedKey, Is.Null);
            Assert.That(gate.Rejection.Status, Is.EqualTo(HostKeyStatus.New));
            Assert.That(_store.Writes, Is.Zero);
        });
    }

    [Test]
    public void SavedKeyIsAccepted()
    {
        _store.Add(_server, TestData.Key(_key.Blob));
        HostKeyGate gate = Gate();
        HostKeyEventArgs e = Event(_key);

        gate.OnHostKeyReceived(this, e);

        Assert.Multiple(() =>
        {
            Assert.That(e.CanTrust, Is.True);
            Assert.That(gate.AcceptedKey, Is.EqualTo(TestData.Key(_key.Blob)));
            Assert.That(gate.Rejection, Is.Null);
        });
    }

    [Test]
    public void ChangedKeyIsRefusedAndNotSaved()
    {
        _store.Add(_server, TestData.Key(_key.Blob));
        HostKeyGate gate = Gate();
        HostKeyEventArgs e = Event(_otherKey);

        gate.OnHostKeyReceived(this, e);

        Assert.Multiple(() =>
        {
            Assert.That(e.CanTrust, Is.False);
            Assert.That(gate.Rejection.Status, Is.EqualTo(HostKeyStatus.Changed));
            Assert.That(gate.Rejection.KnownKey, Is.EqualTo(TestData.Key(_key.Blob)));
            Assert.That(_store.Find(_server), Is.EqualTo(TestData.Key(_key.Blob)));
            Assert.That(_store.Writes, Is.EqualTo(1));
        });
    }

    [Test]
    public void ChangedAlgorithmIsAChangedKey()
    {
        _store.Add(_server, TestData.Key(_key.Blob));
        HostKeyGate gate = Gate();
        HostKeyEventArgs e = Event(FakeHostKey.CreateEcdsa());

        gate.OnHostKeyReceived(this, e);

        Assert.Multiple(() =>
        {
            Assert.That(e.CanTrust, Is.False);
            Assert.That(gate.Rejection.Status, Is.EqualTo(HostKeyStatus.Changed));
        });
    }

    [Test]
    public void StoreFailureIsRefused()
    {
        _store.FailReads = true;
        HostKeyGate gate = Gate();
        HostKeyEventArgs e = Event(_key);

        gate.OnHostKeyReceived(this, e);

        Assert.Multiple(() =>
        {
            Assert.That(e.CanTrust, Is.False);
            Assert.That(gate.Rejection.Status, Is.EqualTo(HostKeyStatus.StoreError));
        });
    }

    [Test]
    public void RepeatedKeyExchangeMustKeepTheKey()
    {
        _store.Add(_server, TestData.Key(_key.Blob));
        HostKeyGate gate = Gate();
        gate.OnHostKeyReceived(this, Event(_key));

        // Even a key which became trusted meanwhile does not replace the key of the session.
        _store.Add(_server, TestData.Key(_otherKey.Blob));
        HostKeyEventArgs same = Event(_key);
        HostKeyEventArgs different = Event(_otherKey);
        gate.OnHostKeyReceived(this, same);
        gate.OnHostKeyReceived(this, different);

        Assert.Multiple(() =>
        {
            Assert.That(same.CanTrust, Is.True);
            Assert.That(different.CanTrust, Is.False);
        });
    }

    [Test]
    public void OnlyTheConfirmedKeyIsAcceptedOnTheSecondAttempt()
    {
        _store.Add(_server, TestData.Key(_otherKey.Blob));
        HostKeyGate gate = new(new HostKeyVerifier(_store), _server, TestData.Key(_key.Blob));
        HostKeyEventArgs e = Event(_otherKey);

        gate.OnHostKeyReceived(this, e);

        Assert.Multiple(() =>
        {
            Assert.That(e.CanTrust, Is.False);
            Assert.That(gate.Rejection.Status, Is.EqualTo(HostKeyStatus.Changed));
        });
    }

    [Test]
    public void UnsupportedAlgorithmIsReported()
    {
        HostKeyVerifier verifier = new(_store);

        HostKeyVerification wrongName = verifier.Verify(_server, "rsa-sha2-256", _key.Blob);
        HostKeyVerification unknownType = verifier.Verify(_server, "ssh-dss", Wire.Concat(Wire.Field("ssh-dss"), Wire.Field(new byte[20])));

        Assert.Multiple(() =>
        {
            Assert.That(wrongName.Status, Is.EqualTo(HostKeyStatus.UnsupportedAlgorithm));
            Assert.That(unknownType.Status, Is.EqualTo(HostKeyStatus.UnsupportedAlgorithm));
            Assert.That(unknownType.Fingerprint, Does.StartWith("SHA256:"));
        });
    }

    [Test]
    public void VerificationDistinguishesNewMatchingAndChangedKeys()
    {
        HostKeyVerifier verifier = new(_store);

        Assert.That(verifier.Verify(_server, "ssh-ed25519", _key.Blob).Status, Is.EqualTo(HostKeyStatus.New));
        _store.Add(_server, TestData.Key(_key.Blob));

        Assert.Multiple(() =>
        {
            Assert.That(verifier.Verify(_server, "ssh-ed25519", _key.Blob).Status, Is.EqualTo(HostKeyStatus.Match));
            Assert.That(verifier.Verify(_server, "ssh-ed25519", _otherKey.Blob).Status, Is.EqualTo(HostKeyStatus.Changed));
            Assert.That(verifier.Verify(TestData.Endpoint("server.example.com", 2222), "ssh-ed25519", _key.Blob).Status, Is.EqualTo(HostKeyStatus.New));
        });
    }

    private static HostKeyEventArgs Event(FakeHostKey key)
    {
        using PasswordConnectionInfo connectionInfo = new("127.0.0.1", 22, Synthetic.User, Synthetic.Password);
        return new HostKeyEventArgs(connectionInfo.HostKeyAlgorithms[key.Algorithm](key.Blob));
    }

    private HostKeyGate Gate() => new(new HostKeyVerifier(_store), _server);
}
