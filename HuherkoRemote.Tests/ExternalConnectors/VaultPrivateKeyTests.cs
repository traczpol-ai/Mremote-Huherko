using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ExternalConnectors;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>The private keys that password vaults keep, and the PuTTY files made of them.</summary>
public class VaultPrivateKeyTests
{
    private SshKeyFiles _keys;

    [OneTimeSetUp]
    public void SetUp() => _keys = new SshKeyFiles();

    [OneTimeTearDown]
    public void TearDown() => _keys.Dispose();

    [TestCaseSource(typeof(SshKeyFiles), nameof(SshKeyFiles.Supported))]
    public void AKeyBecomesAPuttyFile(string kind, int bits, SshKeyFormat format, string phrase)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, bits, format, phrase);

        SshKeyFiles.AssertPuttyFile(VaultPrivateKey.From(key, phrase).ToPuttyFile(), publicKey);
    }

    // 1Password separates the lines of its JSON with CR and LF, and a field for one line of text may lose the last one.
    [Test]
    public void TheEndsOfTheLinesDoNotMatter([Values("ed25519", "rsa")] string kind, [Values(SshKeyFormat.OpenSsh, SshKeyFormat.Pkcs8)] SshKeyFormat format)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, kind == "rsa" ? 2048 : 256, format);

        string text = "\r\n" + key.ReplaceLineEndings("\r\n").TrimEnd();

        SshKeyFiles.AssertPuttyFile(VaultPrivateKey.From(text).ToPuttyFile(), publicKey);
    }

    [Test]
    public void APuttyFileIsReadAgain([Values("", "a phrase for another key")] string phrase)
    {
        (string key, byte[] publicKey) = _keys.Create("ecdsa", 256, SshKeyFormat.OpenSsh);
        string file = Encoding.ASCII.GetString(VaultPrivateKey.From(key).ToPuttyFile());

        SshKeyFiles.AssertPuttyFile(VaultPrivateKey.From(file, phrase).ToPuttyFile(), publicKey);
    }

    // PuTTY asks for the passphrase of its own files.
    [Test]
    public void AnEncryptedPuttyFileWithoutItsPassphraseStaysAsItIs()
    {
        string file = "PuTTY-User-Key-File-3: ssh-ed25519\r\nEncryption: aes256-cbc\r\nmade up";

        Assert.That(Encoding.ASCII.GetString(VaultPrivateKey.From(file).ToPuttyFile()), Is.EqualTo(file + "\r\n"));
        AssertProblem(file, "phrase", PrivateKeyProblem.Passphrase);
    }

    [Test]
    public void AMissingOrWrongPassphraseIsNamed([Values("ed25519", "rsa")] string kind, [Values(SshKeyFormat.OpenSsh, SshKeyFormat.Pkcs8)] SshKeyFormat format, [Values(null, "", "wrong")] string phrase)
    {
        (string key, _) = _keys.Create(kind, kind == "rsa" ? 2048 : 256, format, "made-up phrase");

        AssertProblem(key, phrase, PrivateKeyProblem.Passphrase);
    }

    [Test]
    public void AKeyThatCannotBeUsedIsExplainedWithoutTheKey()
    {
        (string key, _) = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh);
        using ECDsa otherCurve = ECDsa.Create(ECCurve.CreateFromFriendlyName("secp256k1"));

        AssertProblem(_keys.Create("rsa", 1024, SshKeyFormat.Pem).Private, null, PrivateKeyProblem.TooShort);
        AssertProblem(otherCurve.ExportPkcs8PrivateKeyPem(), null, PrivateKeyProblem.Unsupported);
        AssertProblem("not a key", null, PrivateKeyProblem.Unreadable);
        AssertProblem("not a key", "phrase", PrivateKeyProblem.Unreadable);
        AssertProblem(key[..(key.Length / 2)], null, PrivateKeyProblem.Unreadable);
        AssertProblem(key.Remove(100, 4), null, PrivateKeyProblem.Unreadable);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \r\n")]
    public void NoTextIsNoKey(string text) => Assert.That(VaultPrivateKey.From(text, "phrase"), Is.Null);

    [Test]
    public void TheTextOfTheObjectDoesNotShowTheKey() =>
        Assert.That($"{VaultPrivateKey.From("made-up key", "made-up phrase")}", Does.Not.Contain("made-up"));

    private static void AssertProblem(string key, string phrase, PrivateKeyProblem expected)
    {
        VaultPrivateKeyException error = Assert.Throws<VaultPrivateKeyException>(() => VaultPrivateKey.From(key, phrase).ToPuttyFile());

        Assert.That(error.Problem, Is.EqualTo(expected));
        // The libraries quote what they could not read.
        Assert.That(error.InnerException, Is.Null);
        foreach (string line in key.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
            Assert.That(error.ToString(), Does.Not.Contain(line));
    }
}
