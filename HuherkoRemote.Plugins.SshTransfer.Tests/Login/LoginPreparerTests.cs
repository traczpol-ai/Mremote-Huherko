using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Login;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Login;

/// <summary>What a login offers to the server, with keys in every format and with agents.</summary>
public class LoginPreparerTests
{
    private const string Phrase = "made-up phrase";

    private SshKeyFiles _keys;
    private TemporaryDirectory _folder;
    private List<string> _warnings;

    [SetUp]
    public void SetUp()
    {
        _keys = new SshKeyFiles();
        _folder = new TemporaryDirectory();
        _warnings = [];
    }

    [TearDown]
    public void TearDown()
    {
        _folder.Dispose();
        _keys.Dispose();
    }

    private LoginKey Save(string key, string name = "key")
    {
        string path = _folder.File(name);
        File.WriteAllText(path, key);
        return LoginKey.FromFile(path);
    }

    /// <summary>The names of the methods in their order, and the public keys that they offer.</summary>
    private (string Methods, byte[][] Keys) Prepare(SshLogin login, IPassphrasePrompt prompt = null, params ISshAgent[] agents)
    {
        using PreparedLogin prepared = Logins.Preparer(prompt, agents, _warnings.Add).Prepare(login, CancellationToken.None);
        ConnectionInfo connection = prepared.CreateConnectionInfo(TestData.Endpoint("server.example.com", 2222));
        Assert.That((connection.Host, connection.Port, connection.Username), Is.EqualTo(("server.example.com", 2222, login.User)));
        byte[][] keys = connection.AuthenticationMethods.OfType<PrivateKeyAuthenticationMethod>()
            .SelectMany(method => method.KeyFiles).Select(key => key.HostKeyAlgorithms.First().Data).ToArray();
        return (string.Join(' ', connection.AuthenticationMethods.Select(method => method.Name)), keys);
    }

    [TestCaseSource(typeof(SshKeyFiles), nameof(SshKeyFiles.Supported))]
    public void AKeyFileIsOpened(string kind, int bits, SshKeyFormat format, string phrase)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, bits, format, phrase);
        FakePassphrasePrompt prompt = new("wrong", "", phrase);

        (string methods, byte[][] keys) = Prepare(new SshLogin("user", "", Save(key, "id_made_up")), prompt);

        Assert.That(methods, Is.EqualTo("publickey"));
        Assert.That(keys, Is.EqualTo(new[] { publicKey }));
        Assert.That(prompt.Questions, Is.EqualTo(phrase.Length == 0 ? [] : new[] { ("id_made_up", false), ("id_made_up", true), ("id_made_up", true) }));
    }

    [Test]
    public void AFileOfPuttyIsOpened([Values("ed25519", "ecdsa", "rsa")] string kind, [Values(2, 3)] int version, [Values(null, Phrase)] string phrase)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, kind == "rsa" ? 2048 : 256, SshKeyFormat.OpenSsh);
        FakePassphrasePrompt prompt = new("wrong", phrase);

        (_, byte[][] keys) = Prepare(new SshLogin("user", "", Save(PuttyFile.Create(key, version, phrase), "key.ppk")), prompt);

        Assert.That(keys, Is.EqualTo(new[] { publicKey }));
        Assert.That(prompt.Questions, Has.Count.EqualTo(phrase is null ? 0 : 2));
    }

    [Test]
    public void AKeyOfAVaultIsUsedAndItsCopyCleared()
    {
        (string key, byte[] publicKey) = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh);
        LoginKey vaultKey = LoginKey.FromVault("vault", Encoding.ASCII.GetBytes(PuttyFile.Create(key, 2, null)));
        LoginKey copy = vaultKey.Copy();

        (string methods, byte[][] keys) = Prepare(new SshLogin("user", "password", copy));

        // The key first, as PuTTY does.
        Assert.That(methods, Is.EqualTo("publickey password"));
        Assert.That(keys, Is.EqualTo(new[] { publicKey }));
        Assert.That(copy.Content, Is.All.Zero);
        Assert.That(vaultKey.Content, Is.Not.All.Zero);
    }

    [Test]
    public void GivingUpThePassphraseEndsTheLogin()
    {
        string key = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh, Phrase).Private;

        Assert.That(() => Prepare(new SshLogin("user", "password", Save(key)), new FakePassphrasePrompt("wrong")), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void AnUnusableKeyIsNamedAndThePasswordStillUsed()
    {
        LoginKey damaged = Save("made-up secret text", "damaged.ppk");
        LoginKey missing = LoginKey.FromFile(_folder.File("missing.ppk"));

        Assert.That(Prepare(new SshLogin("user", "password", damaged)).Methods, Is.EqualTo("password"));
        Assert.That(Prepare(new SshLogin("user", "password", missing)).Methods, Is.EqualTo("password"));
        Assert.That(_warnings, Has.Count.EqualTo(2));
        Assert.That(_warnings[0], Does.Contain("damaged.ppk").And.Not.Contain("made-up"));
        Assert.That(_warnings[1], Does.Contain("missing.ppk"));
        Assert.That(() => Prepare(new SshLogin("user", "", damaged)), Throws.InvalidOperationException.With.Message.Contains("damaged.ppk"));
    }

    [Test]
    public void KeysOfAnAgentComeAfterThePassword()
    {
        byte[] first = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh).Public, second = _keys.Create("rsa", 2048, SshKeyFormat.OpenSsh).Public;
        ISshAgent[] agents = [new FakeAgent(first, "\0\0\0\u0007ssh-dss"u8.ToArray(), []), new FakeAgent(first, second), new FakeAgent { Failure = "The made-up agent is broken." }];

        (string methods, byte[][] keys) = Prepare(new SshLogin("user", "password", UseAgent: true), null, agents);

        Assert.That(methods, Is.EqualTo("password publickey"));
        Assert.That(keys, Is.EqualTo(new[] { first, second }));
        Assert.That(_warnings, Is.EqualTo(new[] { "The made-up agent is broken." }));
        Assert.That(Prepare(new SshLogin("user", "", UseAgent: true), null, agents).Methods, Is.EqualTo("publickey"));
        Assert.That(Prepare(new SshLogin("user", "", UseAgent: false), null, agents).Methods, Is.EqualTo("password"));
    }

    // As PuTTY does: the public half in the file says which key of the agent it is.
    [Test]
    public void AnEncryptedPuttyFileWhoseKeyIsInTheAgentNeedsNoPassphrase()
    {
        (string key, byte[] publicKey) = _keys.Create("ecdsa", 384, SshKeyFormat.OpenSsh);
        byte[] other = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh).Public;
        FakePassphrasePrompt prompt = new();

        (string methods, byte[][] keys) = Prepare(new SshLogin("user", "", Save(PuttyFile.Create(key, 3, Phrase)), UseAgent: true), prompt, new FakeAgent(other, publicKey));

        Assert.That(methods, Is.EqualTo("publickey"));
        Assert.That(keys, Is.EqualTo(new[] { publicKey }));
        Assert.That(prompt.Questions, Is.Empty);
    }

    [Test]
    public void TheTextOfALoginDoesNotShowItsSecrets()
    {
        SshLogin login = new("user", "made-up password", LoginKey.FromVault("vault", "made-up key"u8.ToArray()));

        Assert.That($"{login} {login.Key} {new { login }}", Does.Not.Contain("made-up"));
    }
}
