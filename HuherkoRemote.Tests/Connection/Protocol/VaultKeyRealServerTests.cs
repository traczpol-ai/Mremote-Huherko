using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.SSH;
using HuherkoRemote.Messages;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

/// <summary>
/// A connection with an SSH key from a made-up 1Password, with the PuTTY of the program and a real OpenSSH server.
/// Tools/Test-SshTransferServer.ps1 sets the server up; without it the tests are ignored.
/// </summary>
[TestFixture]
[Category("RealPutty")]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
[SupportedOSPlatform("windows")]
public class VaultKeyRealServerTests
{
    private SshKeyFiles _keys;
    private string _authorizedKeys;
    private string _log;
    private string _puttyPath;
    private Func<string, bool> _ask;

    private static string Setting(string name) => Environment.GetEnvironmentVariable("HUHERKO_SFTP_" + name) ?? "";

    [SetUp]
    public void SetUp()
    {
        _authorizedKeys = Setting("AUTHORIZED_KEYS");
        if (_authorizedKeys.Length == 0) Assert.Ignore("No test server: HUHERKO_SFTP_AUTHORIZED_KEYS is not set.");

        _keys = new SshKeyFiles();
        _log = Path.Combine(Path.GetTempPath(), $"huherko-putty-{Guid.NewGuid():N}.log");
        _puttyPath = PuttyBase.PuttyPath;
        _ask = PuttyLocalOptions.AskUser;
        PuttyBase.PuttyPath = Path.Combine(TestContext.CurrentContext.TestDirectory, "PuTTYNG.exe");
        PuttyLocalOptions.AskUser = _ => true;
    }

    [TearDown]
    public void TearDown()
    {
        if (_keys == null) return;
        PuttyBase.PuttyPath = _puttyPath;
        PuttyLocalOptions.AskUser = _ask;
        File.WriteAllText(_authorizedKeys, "");
        File.Delete(_log);
        _keys.Dispose();
        _keys = null;
    }

    [TestCase("ed25519", 256, SshKeyFormat.Pkcs8)]
    [TestCase("ed25519", 256, SshKeyFormat.OpenSsh)]
    [TestCase("rsa", 2048, SshKeyFormat.Pkcs8)]
    [TestCase("rsa", 4096, SshKeyFormat.OpenSsh)]
    [TestCase("ecdsa", 256, SshKeyFormat.OpenSsh)]
    [TestCase("ecdsa", 384, SshKeyFormat.Pkcs8)]
    [TestCase("ecdsa", 521, SshKeyFormat.Pem)]
    public void PuttyLogsInWithTheKey(string kind, int bits, SshKeyFormat format)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, bits, format);
        int length = BinaryPrimitives.ReadInt32BigEndian(publicKey);
        File.WriteAllText(_authorizedKeys, $"{Encoding.ASCII.GetString(publicKey, 4, length)} {Convert.ToBase64String(publicKey)} made up\n");
        using FakeOnePassword op = new(FakeOnePassword.SshKeyItem(key));

        string log = LogIn();

        Assert.That(log, Does.Contain("Offer of public key accepted"));
    }

    [Test]
    public void ThePasswordOfTheItemIsUsedIfTheServerRefusesTheKey()
    {
        using FakeOnePassword op = new(FakeOnePassword.SshKeyItem(_keys.Create("ed25519", 256, SshKeyFormat.Pkcs8).Private, null,
            new { id = "a1", type = "CONCEALED", purpose = "PASSWORD", label = "password", value = Setting("PASSWORD") }));

        string log = LogIn();

        Assert.That(log, Does.Contain("Server refused our key").And.Contain("Sent password"));
        Assert.That(log, Does.Not.Contain(Setting("PASSWORD")));
    }

    /// <summary>Opens the connection and returns what PuTTY has logged until the server let it in.</summary>
    private string LogIn()
    {
        ConnectionInfo info = new()
        {
            Name = "real server",
            Protocol = ProtocolType.SSH2,
            Hostname = Setting("HOST"),
            Port = int.Parse(Setting("PORT")),
            Username = Setting("USER"),
            Password = "",
            ExternalCredentialProvider = ExternalCredentialProvider.OnePassword,
            UserViaAPI = "op://vault/key",
            // The host key is not accepted from the user here, and only keys of this connection are to be tried.
            SSHOptions = $"-noagent -sshlog \"{_log}\" " + string.Join(' ', Setting("HOST_KEYS").Split(' ').Select(key => "-hostkey " + key))
        };
        info.Inheritance.TurnOffInheritanceCompletely();
        int messages = Runtime.MessageCollector.Messages.Count();
        using Form window = new() { ClientSize = new Size(800, 600), ShowInTaskbar = false };
        window.Show();
        ProtocolSSH2 protocol = new();
        protocol.InterfaceControl = new InterfaceControl(window, protocol, info);
        try
        {
            bool isConnected = protocol.Connect();
            string Messages() => string.Join(Environment.NewLine, Runtime.MessageCollector.Messages.Skip(messages)
                .Where(message => message.Class is MessageClass.ErrorMsg or MessageClass.WarningMsg).Select(message => message.Text));
            Assert.That(isConnected, Is.True, Messages());

            string log = "";
            Stopwatch elapsed = Stopwatch.StartNew();
            while (!log.Contains("Access granted") && elapsed.Elapsed < TimeSpan.FromSeconds(60) && protocol.isRunning())
            {
                // The window of PuTTY is a child of this one and waits for it.
                Application.DoEvents();
                Thread.Sleep(50);
                log = ReadLog();
            }

            Assert.That(log, Does.Contain("Access granted"), Messages());
            Assert.That(Messages(), Is.Empty);
            return log;
        }
        finally
        {
            protocol.Close();
        }
    }

    private string ReadLog()
    {
        if (!File.Exists(_log)) return "";
        using FileStream file = new(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(file);
        return reader.ReadToEnd();
    }
}
