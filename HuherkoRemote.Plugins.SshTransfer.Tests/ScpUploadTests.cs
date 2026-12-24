using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
public class ScpUploadTests
{
    private TemporaryFile _file;
    private FakeScpUploadClient _client;
    private List<(ulong Transferred, ulong Total)> _progress;
    private List<string> _log;

    [SetUp]
    public void SetUp()
    {
        _file = new TemporaryFile(100_000);
        _client = new FakeScpUploadClient();
        _progress = [];
        _log = [];
    }

    [TearDown]
    public void TearDown()
    {
        _client.Answer();
        _file.Dispose();
    }

    private void Run(CancellationToken cancellationToken = default) =>
        ScpUpload.Run(
            _client,
            _file.Path,
            "/synthetic/file",
            (transferred, total) =>
            {
                lock (_progress)
                {
                    _progress.Add((transferred, total));
                }
            },
            message =>
            {
                lock (_log)
                {
                    _log.Add(message);
                }
            },
            cancellationToken,
            FakeScpTransferService.Timings);

    private Task RunInBackground(CancellationToken cancellationToken = default)
    {
        Task run = Task.Run(() => Run(cancellationToken));
        Assert.That(_client.Waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);
        return run;
    }

    private static Exception FailureOf(Task run)
    {
        Assert.That(((IAsyncResult)run).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(20)), Is.True, "Run did not return.");
        return run.Exception?.GetBaseException();
    }

    [Test]
    public void ASuccessfulUploadSendsTheWholeFileAndReleasesIt()
    {
        Run();

        Assert.That(_client.UploadCalls, Is.EqualTo(1));
        Assert.That(_client.Path, Is.EqualTo("/synthetic/file"));
        Assert.That(_client.BytesRead, Is.EqualTo(_file.Length));
        Assert.That(_client.Source.CanRead, Is.False);
        Assert.That(_client.CloseCalls, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void RunDoesNotReturnBeforeTheServerHasAnswered()
    {
        _client.Hold = true;

        Task run = RunInBackground();

        Assert.That(((IAsyncResult)run).AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(600)), Is.False);
        _client.Answer();
        Assert.That(FailureOf(run), Is.Null);
    }

    [Test]
    public void TheUploadRunsOnAThreadOfItsOwn()
    {
        Run();

        Assert.That(_client.UploadThread, Is.Not.SameAs(Thread.CurrentThread));
        Assert.That(_client.UploadedOnABackgroundThread, Is.True);
    }

    [Test]
    public void AnEmptyFileIsUploaded()
    {
        using TemporaryFile empty = new(0);
        ScpUpload.Run(_client, empty.Path, "/synthetic/file", (_, _) => { }, _ => { }, CancellationToken.None, FakeScpTransferService.Timings);

        Assert.That(_client.UploadCalls, Is.EqualTo(1));
        empty.AssertReleased();
    }

    [Test]
    public void TheErrorOfTheUploadIsThrownUnchanged()
    {
        IOException error = new("scp: Permission denied");
        _client.Result = error;

        Assert.That(Assert.Throws<IOException>(() => Run()), Is.SameAs(error));

        _file.AssertReleased();
    }

    [Test]
    public void TheErrorOfAnUploadWinsOverTheLostConnection()
    {
        InvalidOperationException error = new("Synthetic server error.");
        _client.Result = error;
        _client.OnStep = () => _client.LoseConnection(new IOException("reset"));

        Assert.That(Assert.Throws<InvalidOperationException>(() => Run()), Is.SameAs(error));
    }

    [Test]
    public void ALostConnectionEndsAnUploadWhichWaitsForTheServer()
    {
        _client.Hold = true;
        IOException reset = new("Synthetic connection reset.");
        Task run = RunInBackground();

        _client.LoseConnection(reset);

        Exception failure = FailureOf(run);
        Assert.That(failure, Is.InstanceOf<IOException>());
        Assert.That(failure.InnerException, Is.SameAs(reset));
        Assert.That(_client.CloseCalls, Is.EqualTo(1));
        _file.AssertReleased();
    }

    [Test]
    public void AnUploadWhichNeverReturnsIsGivenUpAndTheFileIsReleased()
    {
        _client.Hold = true;
        _client.StopsWhenClosed = false;
        Task run = RunInBackground();

        _client.LoseConnection(new IOException("reset"));

        Assert.That(FailureOf(run), Is.InstanceOf<IOException>());
        Assert.That(_client.Ended.IsSet, Is.False, "The fake upload should still be waiting.");
        Assert.That(_log, Has.Member("The SCP upload did not stop in time and was given up."));
        _file.AssertReleased();
    }

    [Test]
    public void AnAnswerShortlyAfterTheConnectionWasLostIsStillASuccess()
    {
        _client.Hold = true;
        Task run = RunInBackground();

        _client.LoseConnection(null);
        _client.Answer();

        Assert.That(FailureOf(run), Is.Null);
        Assert.That(_client.CloseCalls, Is.Zero);
    }

    [Test]
    public void ACancelWhileSendingStopsAtTheNextReportWithoutClosingTheConnection()
    {
        using CancellationTokenSource cancellation = new();
        _client.Steps.AddRange([(10, 100), (20, 100), (30, 100)]);
        _client.OnStep = () => cancellation.Cancel();

        Assert.Catch<OperationCanceledException>(() => Run(cancellation.Token));

        Assert.That(_progress, Is.EqualTo(new[] { (10UL, 100UL) }));
        Assert.That(_client.Ended.IsSet, Is.True);
        Assert.That(_client.CloseCalls, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void ACancelWhileWaitingClosesTheConnection()
    {
        using CancellationTokenSource cancellation = new();
        _client.Hold = true;
        Task run = RunInBackground(cancellation.Token);

        cancellation.Cancel();

        Assert.That(FailureOf(run), Is.InstanceOf<OperationCanceledException>());
        Assert.That(_client.CloseCalls, Is.EqualTo(1));
        _file.AssertReleased();
    }

    [Test]
    public void ACancelOfAnUploadWhichNeverReturnsStillReleasesTheFile()
    {
        using CancellationTokenSource cancellation = new();
        _client.Hold = true;
        _client.StopsWhenClosed = false;
        Task run = RunInBackground(cancellation.Token);

        cancellation.Cancel();

        Assert.That(FailureOf(run), Is.InstanceOf<OperationCanceledException>());
        Assert.That(_client.Ended.IsSet, Is.False);
        _file.AssertReleased();
    }

    [Test]
    public void AFailureToCloseDoesNotReplaceTheReason()
    {
        _client.Hold = true;
        _client.StopsWhenClosed = false;
        _client.CloseError = new InvalidOperationException("Synthetic close failure.");
        IOException reset = new("reset");
        Task run = RunInBackground();

        _client.LoseConnection(reset);

        Assert.That(FailureOf(run)?.InnerException, Is.SameAs(reset));
        Assert.That(_log.Any(message => message.Contains("Synthetic close failure.")), Is.True);
    }

    private void Run(ScpUploadTimings timings) =>
        ScpUpload.Run(_client, _file.Path, "/synthetic/file", (_, _) => { }, _ => { }, CancellationToken.None, timings);

    private static ScpUploadTimings ShortSendingIdle =>
        FakeScpTransferService.Timings with { SendingIdle = TimeSpan.FromMilliseconds(200) };

    private static ScpUploadTimings ShortConfirmation =>
        FakeScpTransferService.Timings with { Confirmation = _ => TimeSpan.FromMilliseconds(200) };

    [Test]
    public void TheDefaultTimingsUseTheAgreedLimits()
    {
        Assert.That(ScpUploadTimings.Default.SendingIdle, Is.EqualTo(TransferLimits.SendingIdle));
        Assert.That(ScpUploadTimings.Default.Confirmation(1L << 30), Is.EqualTo(TimeSpan.FromMinutes(7)));
    }

    [Test]
    public void ASilentUploadWithDataLeftFails()
    {
        _client.Steps.Add((10, (ulong)_file.Length));
        _client.Hold = true;

        TimeoutException failure = Assert.Throws<TimeoutException>(() => Run(ShortSendingIdle));

        Assert.That(failure.Message, Does.StartWith("No data was transferred"));
        Assert.That(_client.CloseCalls, Is.EqualTo(1));
        _file.AssertReleased();
    }

    [Test]
    public void AMissingConfirmationFails()
    {
        _client.Hold = true;

        TimeoutException failure = Assert.Throws<TimeoutException>(() => Run(ShortConfirmation));

        Assert.That(failure.Message, Does.StartWith("The server did not confirm the upload"));
        Assert.That(_client.CloseCalls, Is.EqualTo(1));
        _file.AssertReleased();
    }

    [Test]
    public void ASilentUploadWhichNeverReturnsIsGivenUp()
    {
        _client.Hold = true;
        _client.StopsWhenClosed = false;

        Assert.Throws<TimeoutException>(() => Run(ShortConfirmation));

        Assert.That(_client.Ended.IsSet, Is.False, "The fake upload should still be waiting.");
        _file.AssertReleased();
    }

    // The file is complete, so the short limit for data which is left must not apply.
    [Test]
    public void TheWaitForTheConfirmationIsNotLimitedByTheSendingLimit()
    {
        _client.Hold = true;
        ScpUploadTimings timings = FakeScpTransferService.Timings with { SendingIdle = TimeSpan.FromSeconds(1) };
        Task run = Task.Run(() => Run(timings));
        Assert.That(_client.Waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);

        Assert.That(((IAsyncResult)run).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(2)), Is.False);

        _client.Answer();
        Assert.That(FailureOf(run), Is.Null);
    }

    [Test]
    public void ACancelBeforeTheStartDoesNotUpload()
    {
        Assert.Catch<OperationCanceledException>(() => Run(new CancellationToken(canceled: true)));

        Assert.That(_client.UploadCalls, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void AMissingLocalFileIsReported()
    {
        File.Delete(_file.Path);

        Assert.Throws<FileNotFoundException>(() => Run());

        Assert.That(_client.UploadCalls, Is.Zero);
    }

    [Test]
    public void AnUnreadableLocalFileIsReported()
    {
        using (new FileStream(_file.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() => Run());
        }

        Assert.That(_client.UploadCalls, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void AFailingProgressReportEndsTheUploadAndReleasesTheFile()
    {
        InvalidOperationException error = new("Synthetic progress failure.");

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => ScpUpload.Run(
            _client, _file.Path, "/synthetic/file", (_, _) => throw error, _ => { }, CancellationToken.None, FakeScpTransferService.Timings));

        Assert.That(thrown, Is.SameAs(error));
        _file.AssertReleased();
    }
}
