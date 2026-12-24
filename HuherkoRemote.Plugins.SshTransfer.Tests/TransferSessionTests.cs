using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>What the user sees of a transfer, and when.</summary>
[TestFixture]
public class TransferSessionTests
{
    private const string ConnectFailed = "Synthetic connect failure text.";
    private const string UploadFailed = "Synthetic upload failure text.";

    private TemporaryFile _file;
    private EventLog _log;
    private RecordingMessages _messages;
    private RecordingView _view;

    [SetUp]
    public void SetUp()
    {
        _file = new TemporaryFile(1000);
        _log = new EventLog();
        _messages = new RecordingMessages(_log);
        _view = new RecordingView(_log);
    }

    [TearDown]
    public void TearDown() => _file.Dispose();

    private FakeTransferService Transfer(SshTransferProtocol protocol = SshTransferProtocol.Sftp) => new(_file.Path, protocol, _log);

    private TransferSession Session(ITransferService transfer) => new(transfer, _messages, _view, ConnectFailed, UploadFailed);

    private TransferSession RunToEnd(ITransferService transfer)
    {
        TransferSession session = Session(transfer);
        Assert.That(session.Connect(), Is.True);
        session.Run();
        return session;
    }

    private static Thread Start(TransferSession session)
    {
        Thread thread = new(session.Run) { IsBackground = true };
        thread.Start();
        return thread;
    }

    private static void WaitFor(Func<bool> condition) =>
        Assert.That(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(20)), Is.True, "The expected state was not reached.");

    private void AssertFailedWithoutSuccess(TransferSession session)
    {
        Assert.That(session.State, Is.EqualTo(TransferState.Failed));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_messages.Errors, Has.Count.EqualTo(1));
        Assert.That(_view.Progress, Has.No.Member(TransferProgress.Complete));
        Assert.That(_view.Progress.Last(), Is.Zero);
        Assert.That(_log.Snapshot(), Has.Member("disconnect").And.Member("dispose"));
        Assert.That(_log.Snapshot().Last(), Is.EqualTo("running:False"));
    }

    [Test]
    public void SuccessIsReportedOnceAndOnlyAfterTheFileAndTheConnectionAreClosed()
    {
        bool releasedAtSuccess = false;
        _messages.OnMessage = message =>
        {
            if (message.Text.EndsWith(" completed.", StringComparison.Ordinal))
            {
                releasedAtSuccess = _file.CanBeOpenedExclusively();
            }
        };
        FakeTransferService transfer = Transfer();

        TransferSession session = RunToEnd(transfer);

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_messages.Completed, Is.EqualTo(1));
        Assert.That(_messages.Errors, Is.Empty);
        Assert.That(releasedAtSuccess, Is.True);
        Assert.That(transfer.Sftp.EndCalls, Is.EqualTo(1));
        int disposed = _log.IndexOf("dispose");
        Assert.That(_log.IndexOf("disconnect"), Is.InRange(0, disposed - 1));
        Assert.That(_log.IndexOf("progress:100"), Is.GreaterThan(disposed));
        Assert.That(_log.IndexOf("info:Transfer of source.bin completed."), Is.GreaterThan(disposed));
        Assert.That(_log.IndexOf("running:False"), Is.GreaterThan(disposed));
        _file.AssertReleased();
    }

    [Test]
    public void AnErrorOfTheEndIsAFailure()
    {
        FakeTransferService transfer = Transfer();
        transfer.Sftp.Result = new IOException("Synthetic upload failure.");

        TransferSession session = RunToEnd(transfer);

        AssertFailedWithoutSuccess(session);
        Assert.That(transfer.Sftp.EndCalls, Is.EqualTo(1));
        Assert.That(_messages.Errors[0].Text, Does.Contain(UploadFailed).And.Contain("Synthetic upload failure.").And.Contain("missing or incomplete"));
        _file.AssertReleased();
    }

    [Test]
    public void ACompletedOperationIsNotASuccessBeforeTheEndHasReturned()
    {
        using ManualResetEventSlim gate = new(false);
        FakeTransferService transfer = Transfer();
        transfer.Sftp.EndGate = gate;
        transfer.Sftp.Result = new IOException("Synthetic upload failure.");
        TransferSession session = Session(transfer);
        session.Connect();

        Thread thread = Start(session);
        WaitFor(() => transfer.Sftp.EndCalls == 1);

        Assert.That(transfer.Sftp.Upload.IsCompleted, Is.True);
        Assert.That(session.State, Is.EqualTo(TransferState.Uploading));
        Assert.That(_messages.Completed, Is.Zero);
        gate.Set();
        Assert.That(thread.Join(TimeSpan.FromSeconds(20)), Is.True);
        AssertFailedWithoutSuccess(session);
    }

    [Test]
    public void AFailureToConnectReleasesTheConnectionAndReportsIt()
    {
        FakeTransferService transfer = Transfer();
        transfer.ConnectError = new IOException("Synthetic connection failure.");
        TransferSession session = Session(transfer);

        Assert.That(session.Connect(), Is.False);

        AssertFailedWithoutSuccess(session);
        Assert.That(session.IsFinished, Is.True);
        Assert.That(transfer.Sftp.BeginCalls, Is.Zero);
        Assert.That(_messages.Errors[0].Text, Does.Contain(ConnectFailed).And.Contain("Synthetic connection failure."));
    }

    [Test]
    public void AFailureToStartTheUploadIsAFailure()
    {
        FakeTransferService transfer = Transfer();
        transfer.Sftp.BeginError = new InvalidOperationException("Synthetic start failure.");

        TransferSession session = RunToEnd(transfer);

        AssertFailedWithoutSuccess(session);
        Assert.That(transfer.Sftp.EndCalls, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void ProgressRunsFromZeroToOneHundredPercent()
    {
        FakeTransferService transfer = Transfer();
        foreach (ulong bytes in new ulong[] { 0, 250, 250, 500, 1000 })
        {
            transfer.Sftp.Steps.Enqueue(bytes);
        }

        RunToEnd(transfer);

        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 25, 50, 99, 100 }));
    }

    [Test]
    public void ProgressStaysInRangeWhenMoreBytesThanTheFileHasAreReported()
    {
        FakeTransferService transfer = Transfer();
        transfer.Sftp.Steps.Enqueue(5000);

        RunToEnd(transfer);

        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 99, 100 }));
    }

    [Test]
    public void ProgressDoesNotGoBack()
    {
        FakeTransferService transfer = Transfer();
        transfer.Sftp.Steps.Enqueue(500);
        transfer.Sftp.Steps.Enqueue(100);

        RunToEnd(transfer);

        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 50, 100 }));
    }

    [Test]
    public void AnEmptyFileEndsAtOneHundredPercent()
    {
        using TemporaryFile empty = new(0);
        FakeTransferService transfer = new(empty.Path, log: _log);
        transfer.Sftp.Steps.Enqueue(0);

        TransferSession session = RunToEnd(transfer);

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 100 }));
        empty.AssertReleased();
    }

    [Test]
    public void AFailedUploadDoesNotLeaveAnAlmostFullBar()
    {
        FakeTransferService transfer = Transfer();
        transfer.Sftp.Steps.Enqueue(990);
        transfer.Sftp.Result = new IOException("Synthetic upload failure.");

        TransferSession session = RunToEnd(transfer);

        AssertFailedWithoutSuccess(session);
        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 99, 0 }));
    }

    [Test]
    public void ACancelledUploadIsNotReportedAsSuccess()
    {
        FakeTransferService transfer = Transfer();
        transfer.Sftp.Hold = true;
        TransferSession session = Session(transfer);
        session.Connect();
        Thread thread = Start(session);
        WaitFor(() => transfer.Sftp.Upload is not null);

        session.Cancel();

        Assert.That(thread.Join(TimeSpan.FromSeconds(20)), Is.True);
        Assert.That(session.State, Is.EqualTo(TransferState.Cancelled));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_messages.Errors, Is.Empty);
        Assert.That(_messages.All.Count(message => message.Text.Contains("cancelled. The remote file may be incomplete.")), Is.EqualTo(1));
        Assert.That(_view.Progress.Last(), Is.Zero);
        Assert.That(transfer.Sftp.EndCalls, Is.EqualTo(1));
        Assert.That(_log.Snapshot().Last(), Is.EqualTo("running:False"));
        _file.AssertReleased();
    }

    [Test]
    public void ACancelBeforeTheUploadStartsNothing()
    {
        FakeTransferService transfer = Transfer();
        TransferSession session = Session(transfer);
        session.Connect();

        session.Cancel();
        session.Run();

        Assert.That(session.State, Is.EqualTo(TransferState.Cancelled));
        Assert.That(transfer.Sftp.BeginCalls, Is.Zero);
        Assert.That(transfer.Events, Has.No.Member("upload"));
        Assert.That(transfer.Events, Has.Member("dispose"));
        Assert.That(_messages.Completed, Is.Zero);
    }

    [Test]
    public void AFailureWhileClosingAfterSuccessIsOnlyLogged()
    {
        FakeTransferService transfer = Transfer();
        transfer.DisconnectError = new IOException("Synthetic disconnect failure.");

        TransferSession session = RunToEnd(transfer);

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_messages.Completed, Is.EqualTo(1));
        Assert.That(_messages.All.Single(message => message.Kind == "warning").LogOnly, Is.True);
        Assert.That(transfer.Events, Has.Member("dispose"));
    }

    [Test]
    public void AnScpUploadReportsProgressAndSuccess()
    {
        FakeTransferService transfer = Transfer(SshTransferProtocol.Scp);
        transfer.Scp = (progress, _) =>
        {
            progress(500, 1000);
            progress(1000, 1000);
        };

        TransferSession session = RunToEnd(transfer);

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 50, 99, 100 }));
        Assert.That(_messages.Completed, Is.EqualTo(1));
    }

    [Test]
    public void AFailedScpUploadIsAFailureAndLaterProgressIsIgnored()
    {
        Action<ulong, ulong> lateReport = null;
        FakeTransferService transfer = Transfer(SshTransferProtocol.Scp);
        transfer.Scp = (progress, _) =>
        {
            lateReport = progress;
            throw new IOException("Synthetic SCP failure.");
        };

        TransferSession session = RunToEnd(transfer);
        lateReport(500, 1000);

        AssertFailedWithoutSuccess(session);
    }

    [Test]
    public void AnScpUploadWhichFinishesDespiteACancelIsReportedAsItEnded()
    {
        TransferSession session = null;
        FakeTransferService transfer = Transfer(SshTransferProtocol.Scp);
        transfer.Scp = (_, _) => session.Cancel();
        session = Session(transfer);
        session.Connect();

        session.Run();

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
    }

    [Test]
    public void AnErrorNamesTheLocalFileWithoutItsDirectory()
    {
        FakeTransferService transfer = Transfer();
        TransferSession session = Session(transfer);
        session.Connect();
        File.Delete(_file.Path);

        session.Run();

        AssertFailedWithoutSuccess(session);
        Assert.That(_messages.Errors[0].Text, Does.Contain("source.bin"));
        string withDirectory = Path.DirectorySeparatorChar + "source.bin";
        Assert.That(_messages.All.Count(message => message.Text.Contains(withDirectory, StringComparison.OrdinalIgnoreCase)), Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AFailedConnectionDoesNotShowThePassword(bool sftp)
    {
        const string password = "Synthetic-Password-7f3a";
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int closedPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        SshTransferProtocol protocol = sftp ? SshTransferProtocol.Sftp : SshTransferProtocol.Scp;
        TransferSession session = Session(Services.Create("127.0.0.1", closedPort, "synthetic", password, protocol, _file.Path, "/synthetic/file"));

        Assert.That(session.Connect(), Is.False);

        Assert.That(_messages.Errors, Has.Count.EqualTo(1));
        Assert.That(_messages.All.Count(message => message.Text.Contains(password)), Is.Zero);
    }
}
