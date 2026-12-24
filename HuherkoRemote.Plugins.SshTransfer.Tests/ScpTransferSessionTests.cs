using System;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>An SCP upload from connecting to the final message.</summary>
[TestFixture]
public class ScpTransferSessionTests
{
    private TemporaryFile _file;
    private EventLog _log;
    private RecordingMessages _messages;
    private RecordingView _view;
    private FakeScpTransferService _transfer;

    [SetUp]
    public void SetUp()
    {
        _file = new TemporaryFile(100_000);
        _log = new EventLog();
        _messages = new RecordingMessages(_log);
        _view = new RecordingView(_log);
        _transfer = new FakeScpTransferService(_file.Path, _log);
    }

    [TearDown]
    public void TearDown()
    {
        _transfer.Scp.Answer();
        _file.Dispose();
    }

    private TransferSession Session() => new(_transfer, _messages, _view, "connect failed", "upload failed");

    private TransferSession RunToTheEnd()
    {
        TransferSession session = Session();
        Assert.That(session.Connect(), Is.True);
        session.Run();
        return session;
    }

    private (TransferSession Session, Thread Thread) StartHeld()
    {
        _transfer.Scp.Hold = true;
        TransferSession session = Session();
        Assert.That(session.Connect(), Is.True);
        Thread thread = new(session.Run) { IsBackground = true };
        thread.Start();
        Assert.That(_transfer.Scp.Waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);
        return (session, thread);
    }

    private void AssertNoSuccess(TransferSession session, TransferState state)
    {
        Assert.That(session.State, Is.EqualTo(state), string.Join(Environment.NewLine, _messages.All));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(_view.Progress, Has.No.Member(100));
        Assert.That(_view.Progress.Last(), Is.Zero);
        Assert.That(_transfer.Events, Has.Member("dispose"));
        Assert.That(_log.Snapshot().Last(), Is.EqualTo("running:False"));
        _file.AssertReleased();
    }

    [Test]
    public void SuccessIsReportedOnceAfterTheUploadAndTheClosingOfTheClient()
    {
        TransferSession session = RunToTheEnd();

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_messages.Completed, Is.EqualTo(1));
        int uploaded = _log.IndexOf("uploaded:True");
        int disconnect = _log.IndexOf("disconnect");
        int dispose = _log.IndexOf("dispose");
        int complete = _log.IndexOf("progress:100");
        int message = _log.IndexOf("info:Transfer of source.bin completed.");
        Assert.That(uploaded, Is.GreaterThanOrEqualTo(0));
        Assert.That(new[] { uploaded, disconnect, dispose, complete, message }, Is.Ordered.Ascending);
        _file.AssertReleased();
    }

    [Test]
    public void ProgressGoesFromZeroThroughTheMiddleToOneHundred()
    {
        _transfer.Scp.Steps.AddRange([(0, 100), (50, 100), (100, 100)]);

        RunToTheEnd();

        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 50, 99, 100 }));
    }

    [Test]
    public void ProgressNeverExceedsOneHundredAndVeryLargeFilesDoNotOverflow()
    {
        _transfer.Scp.Steps.AddRange([
            (ulong.MaxValue / 4, ulong.MaxValue),
            (long.MaxValue, long.MaxValue),
            (500, 100),
        ]);

        RunToTheEnd();

        Assert.That(_view.Progress, Is.All.InRange(0, 100));
        Assert.That(_view.Progress, Is.Ordered.Ascending);
        Assert.That(_view.Progress.Last(), Is.EqualTo(100));
    }

    [Test]
    public void AnEmptyFileEndsAtOneHundred()
    {
        _transfer.Scp.Steps.Add((0, 0));

        RunToTheEnd();

        Assert.That(_view.Progress, Is.EqualTo(new[] { 0, 100 }));
        Assert.That(_messages.Completed, Is.EqualTo(1));
    }

    [Test]
    public void AFailedUploadIsNotASuccess()
    {
        _transfer.Scp.Steps.Add((100, 100));
        _transfer.Scp.Result = new IOException("scp: No space left on device");

        TransferSession session = RunToTheEnd();

        AssertNoSuccess(session, TransferState.Failed);
        Assert.That(_messages.Errors.Single().Text, Does.Contain("No space left on device"));
    }

    [Test]
    public void ALostConnectionIsAFailure()
    {
        (TransferSession session, Thread thread) = StartHeld();

        _transfer.Scp.LoseConnection(new IOException("Synthetic connection reset."));

        Assert.That(thread.Join(TimeSpan.FromSeconds(20)), Is.True);
        AssertNoSuccess(session, TransferState.Failed);
        Assert.That(_messages.Errors.Single().Text, Does.Contain("connection was lost"));
    }

    [Test]
    public void ACancelledUploadIsNotASuccess()
    {
        (TransferSession session, Thread thread) = StartHeld();

        session.Cancel();

        Assert.That(thread.Join(TimeSpan.FromSeconds(20)), Is.True);
        AssertNoSuccess(session, TransferState.Cancelled);
        Assert.That(_messages.Errors, Is.Empty);
    }

    [Test]
    public void ACleanupFailureDoesNotHideTheUploadError()
    {
        _transfer.Scp.Result = new IOException("Synthetic upload failure.");
        _transfer.DisconnectError = new InvalidOperationException("Synthetic disconnect failure.");
        _transfer.DisposeError = new InvalidOperationException("Synthetic dispose failure.");

        TransferSession session = RunToTheEnd();

        AssertNoSuccess(session, TransferState.Failed);
        Assert.That(_messages.Errors.Single().Text, Does.Contain("Synthetic upload failure."));
        Assert.That(_messages.Errors.Single().Text, Does.Not.Contain("disconnect failure"));
    }

    [Test]
    public void ACleanupFailureAfterSuccessKeepsTheSuccess()
    {
        _transfer.DisconnectError = new InvalidOperationException("Synthetic disconnect failure.");

        TransferSession session = RunToTheEnd();

        Assert.That(session.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_messages.Errors, Is.Empty);
        Assert.That(_transfer.Events, Has.Member("dispose"));
    }

    [Test]
    public void AFailureToConnectDisposesTheClient()
    {
        _transfer.ConnectError = new IOException("Synthetic connection failure.");
        TransferSession session = Session();

        Assert.That(session.Connect(), Is.False);

        Assert.That(_transfer.Events, Has.Member("dispose"));
        Assert.That(_transfer.Events, Has.No.Member("upload"));
        Assert.That(_messages.Completed, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void ALocalFileWhichDisappearsIsReportedWithoutItsDirectory()
    {
        File.Delete(_file.Path);

        TransferSession session = RunToTheEnd();

        Assert.That(session.State, Is.EqualTo(TransferState.Failed));
        Assert.That(_messages.All.Where(message => message.Text.Contains(_file.DirectoryPath)), Is.Empty);
        Assert.That(_transfer.Events, Has.Member("dispose"));
    }
}
