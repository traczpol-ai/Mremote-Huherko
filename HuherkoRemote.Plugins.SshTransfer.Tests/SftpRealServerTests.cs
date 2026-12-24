using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>
/// Uploads to a real test server, set by the HUHERKO_SFTP_* environment variables. Without them every
/// test is ignored. Use a test account only. Nothing is deleted on the server: the names of the files
/// created there start with "prnew13-" and are written to the test output.
/// </summary>
[TestFixture]
[Category("RealSftp")]
public class SftpRealServerTests
{
    private string _host;
    private int _port;
    private string _user;
    private string _password;
    private string _directory;
    private EventLog _log;
    private RecordingMessages _messages;
    private RecordingView _view;

    private static string Setting(string name) => Environment.GetEnvironmentVariable("HUHERKO_SFTP_" + name);

    private static int LargeFileBytes =>
        (int.TryParse(Setting("LARGE_MB"), out int megabytes) && megabytes > 0 ? megabytes : 100) * 1024 * 1024;

    [SetUp]
    public void SetUp()
    {
        _host = Setting("HOST");
        _user = Setting("USER");
        _password = Setting("PASSWORD");
        _directory = Setting("DIR")?.TrimEnd('/');
        _port = int.TryParse(Setting("PORT"), out int port) ? port : 22;
        if (string.IsNullOrEmpty(_host) || string.IsNullOrEmpty(_user) || string.IsNullOrEmpty(_password) || string.IsNullOrEmpty(_directory))
        {
            Assert.Ignore("No test server: set HUHERKO_SFTP_HOST, HUHERKO_SFTP_USER, HUHERKO_SFTP_PASSWORD and HUHERKO_SFTP_DIR.");
        }

        _log = new EventLog();
        _messages = new RecordingMessages(_log);
        _view = new RecordingView(_log);
    }

    private string RemoteName(string label)
    {
        string path = $"{_directory}/prnew13-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8]}-{label}";
        TestContext.Progress.WriteLine($"Remote file: {path}");
        return path;
    }

    private TransferSession Session(TemporaryFile file, string remote, SshTransferProtocol protocol = SshTransferProtocol.Sftp, string host = null, int? port = null, string password = null) =>
        new(
            Services.Create(host ?? _host, port ?? _port, _user, password ?? _password, protocol, file.Path, remote),
            _messages,
            _view,
            "connect failed",
            "upload failed");

    private SftpClient ConnectedClient()
    {
        SftpClient client = new(_host, _port, _user, _password);
        client.Connect();
        return client;
    }

    private void AssertSucceeded(TransferSession session)
    {
        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_messages.Errors, Is.Empty);
        Assert.That(_view.Progress.Last(), Is.EqualTo(100));
    }

    private void AssertSameContent(TemporaryFile file, string remote)
    {
        byte[] expected = file.Sha256();
        using SftpClient client = ConnectedClient();
        long size = client.GetAttributes(remote).Size;
        using Stream stream = client.OpenRead(remote);
        byte[] actual = SHA256.HashData(stream);
        TestContext.Progress.WriteLine($"local {file.Length} B, remote {size} B, SHA-256 {Convert.ToHexString(expected)} / {Convert.ToHexString(actual)}");
        Assert.That(size, Is.EqualTo(file.Length));
        Assert.That(actual, Is.EqualTo(expected));
    }

    private void ReportPartialFile(TemporaryFile file, string remote)
    {
        using SftpClient client = ConnectedClient();
        string state = client.Exists(remote) ? $"{client.GetAttributes(remote).Size} B" : "absent";
        TestContext.Progress.WriteLine($"PARTIAL remote file {remote}: {state} of {file.Length} B. It was left on the server.");
    }

    [TestCase("small", 1024)]
    [TestCase("seven-megabytes", 7_311_360)]
    [TestCase("empty", 0)]
    [TestCase("large", -1)]
    public void AnSftpUploadArrivesComplete(string label, int length)
    {
        using TemporaryFile file = new(length < 0 ? LargeFileBytes : length);
        string remote = RemoteName(label);
        TransferSession session = Session(file, remote);

        Assert.That(session.Connect(), Is.True);
        session.Run();

        AssertSucceeded(session);
        AssertSameContent(file, remote);
        file.AssertReleased();
    }

    [Test]
    public void AnScpUploadStillArrivesComplete()
    {
        using TemporaryFile file = new(7_311_360);
        string remote = RemoteName("scp");
        TransferSession session = Session(file, remote, SshTransferProtocol.Scp);

        Assert.That(session.Connect(), Is.True);
        session.Run();

        AssertSucceeded(session);
        AssertSameContent(file, remote);
        file.AssertReleased();
    }

    [Test]
    public void AMissingRemoteDirectoryIsAFailureAndTheNextTransferWorks()
    {
        using TemporaryFile file = new(1024);
        TransferSession failing = Session(file, $"{_directory}/prnew13-missing-{Guid.NewGuid():N}/file");

        Assert.That(failing.Connect(), Is.True);
        failing.Run();

        Assert.That(failing.State, Is.EqualTo(TransferState.Failed));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_view.Progress.Last(), Is.Zero);

        string remote = RemoteName("after-error");
        TransferSession next = Session(file, remote);
        Assert.That(next.Connect(), Is.True);
        next.Run();

        Assert.That(next.State, Is.EqualTo(TransferState.Succeeded));
        AssertSameContent(file, remote);
        file.AssertReleased();
    }

    [Test]
    public void ADirectoryWithoutPermissionIsAFailure()
    {
        string denied = Setting("DENIED_DIR")?.TrimEnd('/');
        if (string.IsNullOrEmpty(denied))
        {
            Assert.Ignore("Set HUHERKO_SFTP_DENIED_DIR to a directory the test account cannot write to.");
        }

        using TemporaryFile file = new(1024);
        TransferSession session = Session(file, $"{denied}/prnew13-denied-{Guid.NewGuid():N}");

        Assert.That(session.Connect(), Is.True);
        session.Run();

        Assert.That(session.State, Is.EqualTo(TransferState.Failed));
        Assert.That(_messages.Completed, Is.Zero);
        file.AssertReleased();
    }

    [Test]
    public void AWrongPasswordIsReportedWithoutThePassword()
    {
        using TemporaryFile file = new(1024);
        string wrong = "Synthetic-Wrong-" + Guid.NewGuid().ToString("N");
        TransferSession session = Session(file, RemoteName("wrong-password"), password: wrong);

        Assert.That(session.Connect(), Is.False);

        Assert.That(_messages.All.Count(message => message.Text.Contains(wrong)), Is.Zero);
        file.AssertReleased();
    }

    [Test]
    public void ABrokenConnectionDuringALargeUploadIsAFailure()
    {
        using TemporaryFile file = new(LargeFileBytes);
        using InterruptingProxy proxy = new(_host, _port, LargeFileBytes / 4, stall: false);
        string remote = RemoteName("broken");
        TransferSession session = Session(file, remote, host: "127.0.0.1", port: proxy.Port);
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };

        thread.Start();

        Assert.That(thread.Join(TimeSpan.FromMinutes(3)), Is.True, "The upload did not end.");
        Assert.That(proxy.Interrupted.IsSet, Is.True);
        Assert.That(session.State, Is.EqualTo(TransferState.Failed), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_view.Progress, Has.No.Member(100));
        TestContext.Progress.WriteLine(_messages.Errors.Single().Text);
        ReportPartialFile(file, remote);
        file.AssertReleased();
    }

    // The connection falls silent while data is still being sent.
    [Test]
    public void ASilentConnectionCanBeCancelled() => CancelOnASilentConnection(LargeFileBytes, LargeFileBytes / 4, "stalled");

    // Nearly the whole file fits into the socket buffers: everything is sent and the upload waits for
    // the server to confirm the last writes.
    [Test]
    public void ASilentConnectionAtTheEndOfAFileCanBeCancelled() =>
        CancelOnASilentConnection(256 * 1024, 224 * 1024, "stalled-end");

    [Test]
    public void ASilentConnectionAtTheEndOfAFileFailsWithoutBeingCancelled()
    {
        using TemporaryFile file = new(256 * 1024);
        using InterruptingProxy proxy = new(_host, _port, 224 * 1024, stall: true);
        string remote = RemoteName("silent-end");
        TransferSession session = Session(file, remote, host: "127.0.0.1", port: proxy.Port);
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };

        thread.Start();

        Assert.That(
            thread.Join(TransferLimits.SendingIdle + TimeSpan.FromSeconds(60)),
            Is.True,
            "The upload did not end.");
        Assert.That(proxy.Interrupted.IsSet, Is.True);
        Assert.That(session.State, Is.EqualTo(TransferState.Failed), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_view.Progress, Has.No.Member(100));
        string error = _messages.Errors.Single().Text;
        TestContext.Progress.WriteLine(error);
        Assert.That(error, Does.Contain("No data was transferred"));
        Assert.That(_messages.All.Where(message => message.Text.Contains("did not stop in time")), Is.Empty);
        ReportPartialFile(file, remote);
        file.AssertReleased();
    }

    private void CancelOnASilentConnection(int length, int forwarded, string label)
    {
        using TemporaryFile file = new(length);
        using InterruptingProxy proxy = new(_host, _port, forwarded, stall: true);
        string remote = RemoteName(label);
        TransferSession session = Session(file, remote, host: "127.0.0.1", port: proxy.Port);
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };
        thread.Start();
        Assert.That(proxy.Interrupted.Wait(TimeSpan.FromMinutes(3)), Is.True);

        session.Cancel();

        Assert.That(thread.Join(TimeSpan.FromSeconds(60)), Is.True, "The cancelled upload did not end.");
        Assert.That(session.State, Is.EqualTo(TransferState.Cancelled), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_messages.Completed, Is.Zero);
        TestContext.Progress.WriteLine(string.Join(Environment.NewLine, _messages.All));
        // The connection is still silent here, so the library must have been made to give up.
        string[] texts = _messages.All.Select(message => message.Text).ToArray();
        Assert.That(texts.Where(text => text.Contains("did not stop in time")), Is.Empty);
        Assert.That(texts.Where(text => text.Contains("SSH socket")), Is.Empty);
        ReportPartialFile(file, remote);
        file.AssertReleased();
    }
}
