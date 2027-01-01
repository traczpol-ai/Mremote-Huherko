using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins;
using HuherkoRemote.Properties;
using HuherkoRemote.Tests.TestHelpers;
using Microsoft.Win32;
using NUnit.Framework;
using Answer = HuherkoRemote.Connection.VaultSecretConsent.Answer;

namespace HuherkoRemote.Tests.Connection;

/// <summary>Plugins that connect to a server by themselves get the login that the SSH session uses.</summary>
[NonParallelizable] // PATH and settings
[SupportedOSPlatform("windows")]
public class SshLoginReaderTests
{
    private readonly List<string> _questions = [];
    private Func<string, Answer> _ask;
    private string _allowed;
    private Answer _answer;
    private SshKeyFiles _keys;

    [SetUp]
    public void SetUp()
    {
        _ask = VaultSecretConsent.AskUser;
        _allowed = OptionsCredentialsPage.Default.AllowedVaultSecrets;
        OptionsCredentialsPage.Default.AllowedVaultSecrets = "";
        _questions.Clear();
        _answer = Answer.Allow;
        VaultSecretConsent.AskUser = text =>
        {
            _questions.Add(text);
            return _answer;
        };
        _keys = new SshKeyFiles();
        Runtime.MessageCollector.ClearMessages();
    }

    [TearDown]
    public void TearDown()
    {
        _keys.Dispose();
        VaultSecretConsent.AskUser = _ask;
        OptionsCredentialsPage.Default.AllowedVaultSecrets = _allowed;
        OptionsCredentialsPage.Default.Save();
        Runtime.MessageCollector.ClearMessages();
    }

    private static ConnectionInfo Connection(ExternalCredentialProvider provider = ExternalCredentialProvider.None)
    {
        ConnectionInfo info = new()
        {
            Name = "server",
            Protocol = ProtocolType.SSH2,
            Hostname = "server.example.com",
            Port = 22,
            Username = "user",
            Password = "made-up",
            PuttySession = "a session that does not exist",
            ExternalCredentialProvider = provider,
            UserViaAPI = "op://vault/key"
        };
        info.Inheritance.TurnOffInheritanceCompletely();
        return info;
    }

    private static Task<PluginSshLogin> Read(ConnectionInfo info) => ((ISshLoginProvider)new PluginConnectionAdapter(info)).ReadSshLoginAsync();

    [Test]
    public async Task WithoutAVaultItIsTheLoginOfTheConnection()
    {
        PluginSshLogin login = await Read(Connection());

        Assert.That((login.IsFromVault, login.Username, login.Password, login.PrivateKey, login.KeyFile, login.UseAgent), Is.EqualTo((false, "user", "made-up", (byte[])null, "", true)));
        Assert.That(_questions, Is.Empty);
    }

    [Test]
    public async Task TheKeyOf1PasswordIsReadOnceTheUserAllowsIt()
    {
        (string key, byte[] publicKey) = _keys.Create("ed25519", 256, SshKeyFormat.Pkcs8);
        using FakeOnePassword op = new(FakeOnePassword.SshKeyItem(key));

        PluginSshLogin login = await Read(Connection(ExternalCredentialProvider.OnePassword));

        Assert.That(_questions.Single(), Does.Contain("op://vault/key").And.Contain("server.example.com:22"));
        // The password of the connection is not the one of the item.
        Assert.That((login.IsFromVault, login.Username, login.Password), Is.EqualTo((true, "user", "")));
        SshKeyFiles.AssertPuttyFile(login.PrivateKey, publicKey);
        Assert.That(Runtime.MessageCollector.Messages, Is.Empty);
    }

    [Test]
    public async Task ARefusedSecretIsNotRead()
    {
        _answer = Answer.Refuse;
        // Without an op.exe, reading would be reported as an error.
        Assert.That(await Read(Connection(ExternalCredentialProvider.OnePassword)), Is.Null);
        Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Class), Has.None.EqualTo(HuherkoRemote.Messages.MessageClass.ErrorMsg));
    }

    [Test]
    public async Task AFailureOfTheVaultIsReportedAndLeavesNoSecret()
    {
        using FakeOnePassword op = new(new { category = "SSH_KEY", fields = Array.Empty<object>() });

        PluginSshLogin login = await Read(Connection(ExternalCredentialProvider.OnePassword));

        Assert.That((login.IsFromVault, login.Username, login.Password, login.PrivateKey), Is.EqualTo((true, "user", "", (byte[])null)));
        Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Class), Has.One.EqualTo(HuherkoRemote.Messages.MessageClass.ErrorMsg));
    }

    [TestCase(null, null, false)]
    [TestCase("-C -L 8080:localhost:80", null, false)]
    [TestCase("-i C:\\keys\\a.ppk", "C:\\keys\\a.ppk", false)]
    [TestCase("-noagent -i \"C:\\my keys\\a.ppk\" -C", "C:\\my keys\\a.ppk", true)]
    [TestCase("-i C:\\a.ppk -i C:\\b.ppk", "C:\\b.ppk", false)]
    [TestCase("-i \\\\server.example\\share\\key.ppk", null, false)]
    [TestCase("-i //server.example/share/key.ppk", null, false)]
    [TestCase("-i -C", null, false)]
    [TestCase("-i", null, false)]
    public void TheSshOptionsNameAKeyFile(string options, string keyFile, bool noAgent) =>
        Assert.That(SshLoginReader.ReadOptions(options), Is.EqualTo((keyFile, noAgent)));

    [Test]
    public void TheSettingsOfPuttyNameAKeyFile()
    {
        string path = @"Software\Huherko Remote tests " + Guid.NewGuid().ToString("N");
        try
        {
            using (RegistryKey named = Registry.CurrentUser.CreateSubKey(path + @"\my%20server%2B1"))
            {
                named.SetValue("PublicKeyFile", @"C:\keys\a.ppk");
                named.SetValue("TryAgent", 0);
            }

            using (RegistryKey standard = Registry.CurrentUser.CreateSubKey(path + @"\Default%20Settings"))
                standard.SetValue("PublicKeyFile", @"C:\keys\default.ppk");

            Assert.That(PuttyKeySettings.Read(Registry.CurrentUser, path, "my server+1"), Is.EqualTo(new PuttyKeySettings(@"C:\keys\a.ppk", false)));
            Assert.That(PuttyKeySettings.Read(Registry.CurrentUser, path, "Default Settings"), Is.EqualTo(new PuttyKeySettings(@"C:\keys\default.ppk", true)));
            Assert.That(PuttyKeySettings.Read(Registry.CurrentUser, path, ""), Is.EqualTo(new PuttyKeySettings(@"C:\keys\default.ppk", true)));
            Assert.That(PuttyKeySettings.Read(Registry.CurrentUser, path, "other"), Is.EqualTo(PuttyKeySettings.None));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, false);
        }
    }
}
