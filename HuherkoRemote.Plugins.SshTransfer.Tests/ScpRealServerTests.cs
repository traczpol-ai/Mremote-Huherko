using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>
/// SCP uploads to a real test server, set by the HUHERKO_SCP_* environment variables. Without them every
/// test is ignored. Use a test account only. Nothing is deleted on the server: the names of the files
/// created there start with "prnew14-" and are written to the test output. SFTP is used only to check
/// what arrived.
/// </summary>
[TestFixture]
[Category("RealScp")]
public class ScpRealServerTests
{
    // Of a file this small nearly everything fits into the socket buffers, so a proxy which stops
    // after most of it leaves the upload waiting for the last answer of the server.
    private const int SmallFileBytes = 256 * 1024;
    private const int ForwardedOfSmallFile = 224 * 1024;

    private string _host;
    private int _port;
    private string _user;
    private string _password;
    private string _directory;
    private EventLog _log;
    private RecordingMessages _messages;
    private RecordingView _view;

    private static string Setting(string name) => Environment.GetEnvironmentVariable("HUHERKO_SCP_" + name);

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
            Assert.Ignore("No test server: set HUHERKO_SCP_HOST, HUHERKO_SCP_USER, HUHERKO_SCP_PASSWORD and HUHERKO_SCP_DIR.");
        }

        _log = new EventLog();
        _messages = new RecordingMessages(_log);
        _view = new RecordingView(_log);
    }

    private string RemoteName(string label)
    {
        string path = $"{_directory}/prnew14-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8]}-{label}";
        TestContext.Progress.WriteLine($"Remote file: {path}");
        return path;
    }

    private TransferSession Session(TemporaryFile file, string remote, string host = null, int? port = null, string password = null) =>
        new(
            Services.Create(host ?? _host, port ?? _port, _user, password ?? _password, SshTransferProtocol.Scp, file.Path, remote),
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

    private void Upload(TemporaryFile file, string remote)
    {
        TransferSession session = Session(file, remote);
        Assert.That(session.Connect(), Is.True, string.Join(Environment.NewLine, _messages.All));
        session.Run();

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_view.Progress.Last(), Is.EqualTo(100));
        AssertSameContent(file, remote);
    }

    private void AssertFailed(TransferSession session, TransferState state)
    {
        Assert.That(session.State, Is.EqualTo(state), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_view.Progress, Has.No.Member(100));
        Assert.That(_messages.All.Where(message => message.Text.Contains(_password)), Is.Empty);
        TestContext.Progress.WriteLine(string.Join(Environment.NewLine, _messages.All));
    }

    [TestCase("small", 4096)]
    [TestCase("seven-megabytes", 7_311_360)]
    [TestCase("empty", 0)]
    [TestCase("large", -1)]
    public void AnScpUploadArrivesComplete(string label, int length)
    {
        using TemporaryFile file = new(length < 0 ? LargeFileBytes : length);

        Upload(file, RemoteName(label));

        Assert.That(_messages.Errors, Is.Empty);
        Assert.That(_messages.Completed, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void AMissingRemoteDirectoryIsAFailureAndTheNextTransferWorks()
    {
        using TemporaryFile file = new(1024);
        TransferSession failing = Session(file, $"{_directory}/prnew14-missing-{Guid.NewGuid():N}/file");

        Assert.That(failing.Connect(), Is.True);
        failing.Run();

        AssertFailed(failing, TransferState.Failed);
        Upload(file, RemoteName("after-error"));
        file.AssertReleased();
    }

    [Test]
    public void ADirectoryWithoutPermissionIsAFailure()
    {
        string denied = Setting("DENIED_DIR")?.TrimEnd('/');
        if (string.IsNullOrEmpty(denied))
        {
            Assert.Ignore("Set HUHERKO_SCP_DENIED_DIR to a directory the test account cannot write to.");
        }

        using TemporaryFile file = new(1024);
        TransferSession session = Session(file, $"{denied}/prnew14-denied-{Guid.NewGuid():N}");

        Assert.That(session.Connect(), Is.True);
        session.Run();

        AssertFailed(session, TransferState.Failed);
        file.AssertReleased();
    }

    [Test]
    public void AWrongPasswordIsReportedWithoutThePassword()
    {
        using TemporaryFile file = new(1024);
        string wrong = "Synthetic-Wrong-" + Guid.NewGuid().ToString("N");
        TransferSession session = Session(file, RemoteName("wrong-password"), password: wrong);

        Assert.That(session.Connect(), Is.False);

        Assert.That(_messages.All.Where(message => message.Text.Contains(wrong)), Is.Empty);
        file.AssertReleased();
    }

    // Why the plugin watches the upload itself. Depending on the version and on the server, ScpClient.Upload either never returns
    // or throws. It must not return as if the file had arrived.
    [Test]
    public void TheLibraryUploadDoesNotSucceedWhenTheConnectionBreaksBeforeTheConfirmation()
    {
        using TemporaryFile file = new(SmallFileBytes);
        using InterruptingProxy proxy = new(_host, _port, ForwardedOfSmallFile, stall: false);
        string remote = RemoteName("library-broken-end");
        ScpClient client = new("127.0.0.1", proxy.Port, _user, _password);
        client.Connect();
        Exception failure = null;
        Thread thread = new(() =>
        {
            try
            {
                client.Upload(new FileInfo(file.Path), remote);
            }
            catch (Exception ex) when (ex is SshException or IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
            {
                failure = ex;
            }
        })
        { IsBackground = true };

        thread.Start();

        Assert.That(proxy.Interrupted.Wait(TimeSpan.FromMinutes(1)), Is.True);
        bool returned = thread.Join(TimeSpan.FromSeconds(30));
        TestContext.Out.WriteLine($"returned: {returned}, connected: {client.IsConnected}, error: {failure?.GetType().Name}: {failure?.Message}");
        Assert.That(returned && failure == null, Is.False, "The library reported success for an upload that the server did not confirm.");
        Assert.That(file.CanBeOpenedExclusively(), Is.EqualTo(returned), "The local file is held open as long as the upload runs.");
        client.Dispose();
        Assert.That(thread.Join(TimeSpan.FromSeconds(10)), Is.EqualTo(returned), "Disposing the client ended the upload.");
        ReportPartialFile(file, remote);
    }

    [TestCase(true, TestName = "ABrokenConnectionDuringALargeUploadIsAFailure")]
    [TestCase(false, TestName = "ABrokenConnectionBeforeTheConfirmationIsAFailure")]
    public void ABrokenConnectionIsAFailure(bool large)
    {
        using TemporaryFile file = new(large ? LargeFileBytes : SmallFileBytes);
        using InterruptingProxy proxy = new(_host, _port, large ? LargeFileBytes / 4 : ForwardedOfSmallFile, stall: false);
        string remote = RemoteName(large ? "broken" : "broken-end");
        TransferSession session = Session(file, remote, host: "127.0.0.1", port: proxy.Port);
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };

        thread.Start();

        Assert.That(thread.Join(TimeSpan.FromMinutes(3)), Is.True, "The upload did not end.");
        Assert.That(proxy.Interrupted.IsSet, Is.True);
        AssertFailed(session, TransferState.Failed);
        ReportPartialFile(file, remote);
        file.AssertReleased();
        using TemporaryFile next = new(1024);
        Upload(next, RemoteName("after-broken"));
    }

    // Of the small file everything is handed over, so only the limit for the confirmation applies to it.
    [TestCase(true, TestName = "ASilentConnectionFailsByItselfWhileSending")]
    [TestCase(false, TestName = "ASilentConnectionFailsByItselfWhileWaitingForTheConfirmation")]
    public void ASilentConnectionFailsByItself(bool large)
    {
        using TemporaryFile file = new(large ? LargeFileBytes : SmallFileBytes);
        using InterruptingProxy proxy = new(_host, _port, large ? LargeFileBytes / 4 : ForwardedOfSmallFile, stall: true);
        string remote = RemoteName(large ? "silent" : "silent-end");
        TransferSession session = Session(file, remote, host: "127.0.0.1", port: proxy.Port);
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };
        TimeSpan limit = large ? TransferLimits.SendingIdle : TransferLimits.Confirmation(file.Length);

        thread.Start();
        Assert.That(proxy.Interrupted.Wait(TimeSpan.FromMinutes(3)), Is.True);

        Assert.That(thread.Join(limit + TimeSpan.FromSeconds(60)), Is.True, "The upload did not end.");
        AssertFailed(session, TransferState.Failed);
        Assert.That(
            _messages.Errors.Single().Text,
            Does.Contain(large ? "No data was transferred" : "The server did not confirm the upload"));
        ReportPartialFile(file, remote);
        file.AssertReleased();
    }

    [TestCase(true, TestName = "ASilentConnectionCanBeCancelledWhileSending")]
    [TestCase(false, TestName = "ASilentConnectionCanBeCancelledWhileWaitingForTheConfirmation")]
    public void ASilentConnectionCanBeCancelled(bool large)
    {
        using TemporaryFile file = new(large ? LargeFileBytes : SmallFileBytes);
        using InterruptingProxy proxy = new(_host, _port, large ? LargeFileBytes / 4 : ForwardedOfSmallFile, stall: true);
        string remote = RemoteName(large ? "stalled" : "stalled-end");
        TransferSession session = Session(file, remote, host: "127.0.0.1", port: proxy.Port);
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };
        thread.Start();
        Assert.That(proxy.Interrupted.Wait(TimeSpan.FromMinutes(3)), Is.True);

        session.Cancel();

        Assert.That(thread.Join(TimeSpan.FromSeconds(60)), Is.True, "The cancelled upload did not end.");
        AssertFailed(session, TransferState.Cancelled);
        ReportPartialFile(file, remote);
        file.AssertReleased();
    }
}
