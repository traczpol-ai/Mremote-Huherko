using System;
using System.Linq;
using System.Threading.Tasks;
using ExternalConnectors;
using ExternalConnectors.OP;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>Reads items with and without an SSH key through a made-up op.exe.</summary>
[NonParallelizable] // PATH
public class OnePasswordSshKeyTests
{
    private const string Reference = "op://Private/Server%20key?account=firma";

    private SshKeyFiles _keys;

    [OneTimeSetUp]
    public void SetUp() => _keys = new SshKeyFiles();

    [OneTimeTearDown]
    public void TearDown() => _keys.Dispose();

    [Test]
    public void TheKeyOfAnItemIsRead([Values("ed25519", "rsa")] string kind, [Values(SshKeyFormat.Pkcs8, SshKeyFormat.OpenSsh)] SshKeyFormat format)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, kind == "rsa" ? 2048 : 256, format);
        using FakeOnePassword op = new(FakeOnePassword.SshKeyItem(key.ReplaceLineEndings("\r\n")));

        OnePasswordCli.ReadPassword(Reference, out string username, out string password, out string domain, out VaultPrivateKey privateKey);

        Assert.That((username, password, domain), Is.EqualTo(("", "", "")));
        SshKeyFiles.AssertPuttyFile(privateKey.ToPuttyFile(), publicKey);
        Assert.That(op.Arguments, Is.EqualTo(new[] { "item", "get", "Server key", "--account", "firma", "--vault", "private", "--format", "json" }));
    }

    [Test]
    public async Task TheLoginBesideTheKeyIsReadToo()
    {
        (string key, byte[] publicKey) = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh);
        using FakeOnePassword op = new(FakeOnePassword.SshKeyItem("", key,
            new { id = "a1", type = "STRING", label = "username", value = "anna" }, new { id = "a2", type = "CONCEALED", purpose = "PASSWORD", label = "password", value = "made-up" }));
        string username = "", password = "", domain = "";
        VaultPrivateKey privateKey = null;

        OnePasswordRead read = await OnePasswordCli.ReadPasswordAsync(Reference);
        OnePasswordCli.ReadPassword(read, Reference, ref username, ref password, ref domain, ref privateKey);

        Assert.That((username, password), Is.EqualTo(("anna", "made-up")));
        // Without a value, the key is taken from the form for OpenSSH.
        SshKeyFiles.AssertPuttyFile(privateKey.ToPuttyFile(), publicKey);
    }

    [Test]
    public void AnItemWithoutAKeyWorksAsBefore()
    {
        using FakeOnePassword op = new(new
        {
            category = "LOGIN",
            fields = new object[]
            {
                new { id = "username", type = "STRING", purpose = "USERNAME", label = "username", value = "anna" },
                new { id = "password", type = "CONCEALED", purpose = "PASSWORD", label = "password", value = "Zażółć" },
                new { id = "a1", type = "STRING", label = "domain", value = "FIRMA" }
            }
        });

        OnePasswordCli.ReadPassword(Reference, out string username, out string password, out string domain, out VaultPrivateKey privateKey);

        Assert.That((username, password, domain, privateKey), Is.EqualTo(("anna", "Zażółć", "FIRMA", (VaultPrivateKey)null)));
    }

    [Test]
    public void AnItemWithNeitherIsAnErrorWithoutItsContent()
    {
        using FakeOnePassword op = new(new { category = "SSH_KEY", fields = new[] { new { id = "x", type = "STRING", label = "note", value = "made-up secret" } } });

        Exception error = Assert.Throws<OnePasswordCliException>(() => OnePasswordCli.ReadPassword(Reference, out _, out _, out _, out _));

        Assert.That(error.ToString(), Does.Not.Contain("made-up"));
    }
}
