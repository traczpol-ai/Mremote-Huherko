using System;
using System.Linq;
using System.Security.Cryptography;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
public class HostPublicKeyTests
{
    // Key bytes 0x00..0x1F. The fingerprint was computed independently and confirmed with "ssh-keygen -lf".
    private const string VectorKey = "AAAAC3NzaC1lZDI1NTE5AAAAIAABAgMEBQYHCAkKCwwNDg8QERITFBUWFxgZGhscHR4f";
    private const string VectorFingerprint = "SHA256:ZkAslGjFiUHdGf/WUL8rQvkib4PTvQatUV0OUQSncCA";

    [Test]
    public void FingerprintMatchesOpenSsh()
    {
        HostPublicKey key = TestData.Key(Convert.FromBase64String(VectorKey));

        Assert.Multiple(() =>
        {
            Assert.That(key.Fingerprint, Is.EqualTo(VectorFingerprint));
            Assert.That(key.ToBase64(), Is.EqualTo(VectorKey));
        });
    }

    [Test]
    public void Ed25519KeyIsRead()
    {
        AssertKey(FakeHostKey.CreateEd25519(), "ssh-ed25519");
    }

    [Test]
    public void EcdsaKeyIsRead()
    {
        AssertKey(FakeHostKey.CreateEcdsa(), "ecdsa-sha2-nistp256");
    }

    [Test]
    public void RsaKeyIsRead()
    {
        AssertKey(FakeHostKey.CreateRsa(), "ssh-rsa");
    }

    [TestCase("nistp384")]
    [TestCase("nistp521")]
    public void LargerEcdsaKeyIsRead(string curve)
    {
        using ECDsa ecdsa = ECDsa.Create(curve == "nistp384" ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP521);

        HostPublicKey key = TestData.Key(FakeHostKey.EcdsaBlob(ecdsa, curve));

        Assert.That(key.KeyType, Is.EqualTo("ecdsa-sha2-" + curve));
    }

    [TestCase("ssh-dss")]
    [TestCase("sk-ssh-ed25519@openssh.com")]
    [TestCase("ssh-ed25519-cert-v01@openssh.com")]
    [TestCase("unknown")]
    public void UnknownKeyTypeIsRejected(string keyType)
    {
        byte[] blob = Wire.Concat(Wire.Field(keyType), Wire.Field(new byte[32]));

        Assert.That(HostPublicKey.TryParse(blob, out _), Is.False);
    }

    [Test]
    public void MalformedKeyIsRejected()
    {
        byte[] good = TestData.Ed25519Blob(1);

        Assert.Multiple(() =>
        {
            Assert.That(HostPublicKey.TryParse(null, out _), Is.False);
            Assert.That(HostPublicKey.TryParse(Array.Empty<byte>(), out _), Is.False);
            Assert.That(HostPublicKey.TryParse(good[..^1], out _), Is.False, "truncated");
            Assert.That(HostPublicKey.TryParse(Wire.Concat(good, new byte[] { 0 }), out _), Is.False, "trailing byte");
            Assert.That(HostPublicKey.TryParse(Wire.Concat(good, Wire.Field("x")), out _), Is.False, "extra field");
            Assert.That(HostPublicKey.TryParse(Wire.Concat(Wire.Field("ssh-ed25519"), Wire.Field(new byte[31])), out _), Is.False, "short key");
            Assert.That(HostPublicKey.TryParse(Wire.Concat(Wire.Field("ssh-ed25519"), Wire.UInt32(uint.MaxValue)), out _), Is.False, "length");
            Assert.That(HostPublicKey.TryParse(Wire.Concat(Wire.Field("ecdsa-sha2-nistp256"), Wire.Field("nistp384"), Wire.Field(new byte[65])), out _), Is.False, "curve");
        });
    }

    [TestCase("ssh-rsa", "ssh-rsa", true)]
    [TestCase("rsa-sha2-256", "ssh-rsa", true)]
    [TestCase("rsa-sha2-512", "ssh-rsa", true)]
    [TestCase("ssh-ed25519", "ssh-ed25519", true)]
    [TestCase("rsa-sha2-256", "ssh-ed25519", false)]
    [TestCase("ssh-ed25519", "ssh-rsa", false)]
    [TestCase("ssh-ed25519-cert-v01@openssh.com", "ssh-ed25519", false)]
    public void AlgorithmMustFitTheKeyType(string algorithm, string keyType, bool expected)
    {
        Assert.That(HostPublicKey.IsAlgorithmForKeyType(algorithm, keyType), Is.EqualTo(expected));
    }

    [Test]
    public void FingerprintIsUnpaddedSha256AsInSshNet()
    {
        FakeHostKey fake = FakeHostKey.CreateEd25519();
        using PasswordConnectionInfo connectionInfo = new("127.0.0.1", 22, Synthetic.User, Synthetic.Password);
        HostKeyEventArgs sshNet = new(connectionInfo.HostKeyAlgorithms[fake.Algorithm](fake.Blob));

        string fingerprint = TestData.Key(fake.Blob).Fingerprint;

        Assert.Multiple(() =>
        {
            Assert.That(fingerprint, Does.StartWith("SHA256:"));
            Assert.That(fingerprint, Does.Not.Contain("="));
            Assert.That(fingerprint, Has.Length.EqualTo(50));
            Assert.That(fingerprint, Is.EqualTo("SHA256:" + sshNet.FingerPrintSHA256));
        });
    }

    [Test]
    public void OnlyIdenticalKeyBytesAreEqual()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TestData.Key(TestData.Ed25519Blob(1)), Is.EqualTo(TestData.Key(TestData.Ed25519Blob(1))));
            Assert.That(TestData.Key(TestData.Ed25519Blob(1)), Is.Not.EqualTo(TestData.Key(TestData.Ed25519Blob(2))));
        });
    }

    [Test]
    public void CertificateAlgorithmsAreNotNegotiated()
    {
        using PasswordConnectionInfo connectionInfo = new("127.0.0.1", 22, Synthetic.User, Synthetic.Password);

        HostKeyAlgorithmPolicy.Apply(connectionInfo, null);

        string[] names = connectionInfo.HostKeyAlgorithms.Keys.ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(names.Any(name => name.Contains("cert", StringComparison.Ordinal)), Is.False);
            Assert.That(names, Does.Contain("ssh-ed25519").And.Contain("ecdsa-sha2-nistp256").And.Contain("rsa-sha2-256"));
        });
    }

    [Test]
    public void TypeOfTheSavedKeyIsPreferred()
    {
        using PasswordConnectionInfo connectionInfo = new("127.0.0.1", 22, Synthetic.User, Synthetic.Password);

        HostKeyAlgorithmPolicy.Apply(connectionInfo, TestData.Key(FakeHostKey.CreateRsa().Blob));

        string[] names = connectionInfo.HostKeyAlgorithms.Keys.ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(names.Take(3), Is.EqualTo(new[] { "rsa-sha2-512", "rsa-sha2-256", "ssh-rsa" }));
            Assert.That(names, Does.Contain("ssh-ed25519"), "other types stay offered, so that a change is detected");
        });
    }

    private static void AssertKey(FakeHostKey fake, string keyType)
    {
        HostPublicKey key = TestData.Key(fake.Blob);

        Assert.Multiple(() =>
        {
            Assert.That(key.KeyType, Is.EqualTo(keyType));
            Assert.That(Convert.FromBase64String(key.ToBase64()), Is.EqualTo(fake.Blob));
        });
    }
}
