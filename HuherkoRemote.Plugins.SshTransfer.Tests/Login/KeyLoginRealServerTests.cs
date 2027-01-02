using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Browser;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Login;

/// <summary>
/// Logs in to the test server of <see cref="SftpRealServerTests"/> with keys. HUHERKO_SFTP_AUTHORIZED_KEYS names its file with
/// the public keys that may log in, which the tests overwrite.
/// </summary>
[TestFixture]
[Category("RealSftp")]
[NonParallelizable]
public class KeyLoginRealServerTests
{
    private const string Phrase = "made-up phrase";

    private SshKeyFiles _keys;
    private TemporaryDirectory _folder;
    private string _authorizedKeys;

    private static string Setting(string name) => Environment.GetEnvironmentVariable("HUHERKO_SFTP_" + name) ?? "";

    [SetUp]
    public void SetUp()
    {
        _authorizedKeys = Setting("AUTHORIZED_KEYS");
        if (_authorizedKeys.Length == 0)
        {
            Assert.Ignore("No test server with keys: set HUHERKO_SFTP_AUTHORIZED_KEYS and the variables of SftpRealServerTests.");
        }

        _keys = new SshKeyFiles();
        _folder = new TemporaryDirectory();
    }

    [TearDown]
    public void TearDown()
    {
        if (_keys is null)
        {
            return;
        }

        File.WriteAllText(_authorizedKeys, "");
        _folder.Dispose();
        _keys.Dispose();
        _keys = null;
    }

    private void Authorize(byte[] publicKey)
    {
        string type = Encoding.ASCII.GetString(publicKey, 4, publicKey[3]);
        File.WriteAllText(_authorizedKeys, $"{type} {Convert.ToBase64String(publicKey)} made up\n");
    }

    private string Save(string key)
    {
        string path = _folder.File("key-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, key);
        return path;
    }

    private static IReadOnlyList<RemoteEntry> List(SshLogin login, params ISshAgent[] agents)
    {
        HostEndpoint endpoint = TestData.Endpoint(Setting("HOST"), int.Parse(Setting("PORT")));
        HostKeyConnector connector = new(new MemoryHostKeyStore(), new RecordingPrompt(HostKeyDecision.Trust), _ => { });
        using PreparedLogin prepared = Logins.Preparer(new FakePassphrasePrompt(Phrase), agents).Prepare(login, CancellationToken.None);
        using SshNetRemoteFiles files = new(connector.Connect(endpoint, () => SecureTransferService.CreateSftpClient(prepared.CreateConnectionInfo(endpoint))), _ => { });
        return files.List(".", CancellationToken.None).Entries;
    }

    private static IEnumerable<TestCaseData> KeyFiles() => SshKeyFiles.Supported().Where(data => (string)data.Arguments[3] == "");

    [TestCaseSource(nameof(KeyFiles))]
    public void AKeyFileLogsIn(string kind, int bits, SshKeyFormat format, string phrase)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, bits, format, phrase);
        Authorize(publicKey);

        Assert.That(List(new SshLogin(Setting("USER"), "", LoginKey.FromFile(Save(key)))), Is.Not.Empty);
    }

    [Test]
    public void AnEncryptedFileOfPuttyLogsIn([Values("ed25519", "ecdsa", "rsa")] string kind, [Values(2, 3)] int version)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, kind == "rsa" ? 3072 : 256, SshKeyFormat.OpenSsh);
        Authorize(publicKey);

        Assert.That(List(new SshLogin(Setting("USER"), "", LoginKey.FromFile(Save(PuttyFile.Create(key, version, Phrase))))), Is.Not.Empty);
    }

    [Test]
    public void AScpUploadUsesTheKey()
    {
        (string key, byte[] publicKey) = _keys.Create("ed25519", 256, SshKeyFormat.OpenSsh);
        Authorize(publicKey);
        using TemporaryFile file = new(100_000);
        RecordingMessages messages = new();
        TransferSession session = new(
            new SecureTransferService(
                TestData.Endpoint(Setting("HOST"), int.Parse(Setting("PORT"))),
                new SshLogin(Setting("USER"), "", LoginKey.FromFile(Save(key))),
                Logins.Preparer(),
                SshTransferProtocol.Scp,
                file.Path,
                Setting("DIR") + "/key-" + Guid.NewGuid().ToString("N"),
                new HostKeyConnector(new MemoryHostKeyStore(), new RecordingPrompt(HostKeyDecision.Trust), _ => { })),
            messages,
            new RecordingView(new Support.EventLog()),
            "connect failed",
            "upload failed");

        Assert.That(session.Connect(), Is.True, string.Join(Environment.NewLine, messages.All));
        session.Run();

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded), string.Join(Environment.NewLine, messages.All));
    }

    [Test]
    public void ARefusedKeyIsFollowedByThePassword()
    {
        LoginKey key = LoginKey.FromFile(Save(_keys.Create("ed25519", 256, SshKeyFormat.OpenSsh).Private));

        Assert.That(List(new SshLogin(Setting("USER"), Setting("PASSWORD"), key)), Is.Not.Empty);
        Assert.That(() => List(new SshLogin(Setting("USER"), "", key)), Throws.InstanceOf<Renci.SshNet.Common.SshAuthenticationException>());
    }

    [Test]
    public void TheAgentOfWindowsLogsIn([Values("ed25519", "ecdsa", "rsa")] string kind)
    {
        (string key, byte[] publicKey) = _keys.Create(kind, kind == "rsa" ? 2048 : 256, SshKeyFormat.OpenSsh);
        Authorize(publicKey);
        string file = Save(key);
        SshAgentClient agent = new(new OpenSshAgentPipe());
        RunSshAdd(file);
        try
        {
            Assert.That(agent.GetKeys(CancellationToken.None), Has.Some.EqualTo(publicKey));
            Assert.That(List(new SshLogin(Setting("USER"), "", UseAgent: true), agent), Is.Not.Empty);

            // The passphrase that the prompt would give is not the one of this file.
            LoginKey encrypted = LoginKey.FromFile(Save(PuttyFile.Create(key, 3, "another phrase")));
            Assert.That(List(new SshLogin(Setting("USER"), "", encrypted, UseAgent: true), agent), Is.Not.Empty);
        }
        finally
        {
            RunSshAdd("-D");
        }
    }

    private static void RunSshAdd(string argument)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh-add.exe"))
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        string error = process.StandardError.ReadToEnd();
        Assert.That(process.WaitForExit(30_000), Is.True);
        Assert.That(process.ExitCode, Is.Zero, error);
    }
}
