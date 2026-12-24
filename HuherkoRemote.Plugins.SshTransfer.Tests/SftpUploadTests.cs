using System;
using System.IO;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>The lifecycle of one SFTP upload, against a fake client.</summary>
[TestFixture]
public class SftpUploadTests
{
    private static void Run(FakeSftpUploadClient client, string sourceFile, CancellationToken cancellationToken = default, Action<ulong, ulong> progress = null) =>
        SftpUpload.Run(client, sourceFile, "/synthetic/file", progress ?? ((_, _) => { }), _ => { }, cancellationToken, FakeTransferService.Timings);

    [Test]
    public void ASuccessfulUploadIsEndedExactlyOnceAndReleasesTheFile()
    {
        using TemporaryFile file = new();
        bool lockedWhileRunning = false;
        FakeSftpUploadClient client = new() { OnBegin = _ => lockedWhileRunning = !file.CanBeOpenedExclusively() };

        Run(client, file.Path);

        Assert.That(client.EndCalls, Is.EqualTo(1));
        Assert.That(lockedWhileRunning, Is.True, "The check for open handles has no effect.");
        Assert.That(client.Upload.Input.CanRead, Is.False);
        file.AssertReleased();
    }

    [Test]
    public void AFailedUploadThrowsTheErrorOfTheEndAndReleasesTheFile()
    {
        using TemporaryFile file = new();
        IOException error = new("Synthetic upload failure.");
        FakeSftpUploadClient client = new() { Result = error };

        IOException thrown = Assert.Throws<IOException>(() => Run(client, file.Path));

        Assert.That(thrown, Is.SameAs(error));
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void AFailureToStartIsThrownAndNothingIsEnded()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new() { BeginError = new InvalidOperationException("Synthetic start failure.") };

        Assert.Throws<InvalidOperationException>(() => Run(client, file.Path));

        Assert.That(client.EndCalls, Is.Zero);
        file.AssertReleased();
    }

    [Test]
    public void AMissingSourceFileStartsNoUpload()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new();

        Assert.Throws<FileNotFoundException>(() => Run(client, file.Path + ".missing"));

        Assert.That(client.BeginCalls, Is.Zero);
    }

    [Test]
    public void TheSourceIsOpenedForReadingOnly()
    {
        using TemporaryFile file = new();
        bool writable = true;
        FakeSftpUploadClient client = new() { OnBegin = upload => writable = upload.Input.CanWrite };

        Run(client, file.Path);

        Assert.That(writable, Is.False);
    }

    [Test]
    public void AReadOnlyFileCanBeUploaded()
    {
        using TemporaryFile file = new();
        File.SetAttributes(file.Path, FileAttributes.ReadOnly);
        FakeSftpUploadClient client = new();

        Assert.DoesNotThrow(() => Run(client, file.Path));
    }

    [Test]
    public void ACancelledUploadThrowsAlthoughTheLibraryEndsItWithoutAnError()
    {
        using TemporaryFile file = new();
        using CancellationTokenSource cancellation = new();
        FakeSftpUploadClient client = new() { Hold = true, OnBegin = _ => cancellation.Cancel() };

        Assert.Throws<OperationCanceledException>(() => Run(client, file.Path, cancellation.Token));

        Assert.That(client.CancelCalls, Is.EqualTo(1));
        Assert.That(client.AbortCalls, Is.Zero);
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void ACancelSeenAfterTheUploadCompletedIsStillNotASuccess()
    {
        using TemporaryFile file = new();
        using CancellationTokenSource cancellation = new();
        FakeSftpUploadClient client = new() { OnBegin = _ => cancellation.Cancel() };

        Assert.Throws<OperationCanceledException>(() => Run(client, file.Path, cancellation.Token));

        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void ACancelBeforeTheStartBeginsNothing()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new();

        Assert.Throws<OperationCanceledException>(() => Run(client, file.Path, new CancellationToken(canceled: true)));

        Assert.That(client.BeginCalls, Is.Zero);
        file.AssertReleased();
    }

    [Test]
    public void AnUploadWhichIgnoresTheCancelIsStoppedByClosingTheConnection()
    {
        using TemporaryFile file = new();
        using CancellationTokenSource cancellation = new();
        FakeSftpUploadClient client = new() { Hold = true, StopsWhenCancelled = false, OnBegin = _ => cancellation.Cancel() };

        Assert.Throws<OperationCanceledException>(() => Run(client, file.Path, cancellation.Token));

        Assert.That(client.AbortCalls, Is.EqualTo(1));
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void AnUploadWhichNeverStopsDoesNotBlockAndIsEndedOnceWhenItCompletes()
    {
        using TemporaryFile file = new();
        using CancellationTokenSource cancellation = new();
        FakeSftpUploadClient client = new()
        {
            Hold = true,
            StopsWhenCancelled = false,
            StopsWhenAborted = false,
            OnBegin = _ => cancellation.Cancel(),
        };

        Assert.Throws<OperationCanceledException>(() => Run(client, file.Path, cancellation.Token));

        Assert.That(client.EndCalls, Is.Zero);
        file.AssertReleased();

        client.Upload.Complete();
        Assert.That(SpinWait.SpinUntil(() => client.EndCalls == 1, TimeSpan.FromSeconds(20)), Is.True);
    }

    private static void Run(FakeSftpUploadClient client, string sourceFile, SftpUploadTimings timings) =>
        SftpUpload.Run(client, sourceFile, "/synthetic/file", (_, _) => { }, _ => { }, CancellationToken.None, timings);

    private static SftpUploadTimings ShortSendingIdle =>
        FakeTransferService.Timings with { SendingIdle = TimeSpan.FromMilliseconds(200) };

    [Test]
    public void TheDefaultTimingsUseTheAgreedLimits()
    {
        Assert.That(SftpUploadTimings.Default.SendingIdle, Is.EqualTo(TransferLimits.SendingIdle));
        Assert.That(SftpUploadTimings.Default.Confirmation(1L << 30), Is.EqualTo(TimeSpan.FromMinutes(7)));
    }

    [Test]
    public void TheLibraryIsGivenTheConfirmationLimitOfTheFile()
    {
        using TemporaryFile file = new(3 * 1024 * 1024);
        FakeSftpUploadClient client = new();

        Run(client, file.Path, SftpUploadTimings.Default);

        Assert.That(client.AnswerTimeout, Is.EqualTo(TransferLimits.Confirmation(file.Length)));
    }

    [Test]
    public void AnUploadWithoutProgressIsStoppedAndFails()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new() { Hold = true };

        TimeoutException failure = Assert.Throws<TimeoutException>(() => Run(client, file.Path, ShortSendingIdle));

        Assert.That(failure.Message, Does.StartWith("No data was transferred"));
        Assert.That(client.CancelCalls, Is.EqualTo(1));
        Assert.That(client.AbortCalls, Is.Zero);
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void AMissingConfirmationStopsTheUploadAndFails()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new() { Hold = true };
        client.Steps.Enqueue((ulong)file.Length);
        SftpUploadTimings timings = FakeTransferService.Timings with { Confirmation = _ => TimeSpan.FromMilliseconds(200) };

        TimeoutException failure = Assert.Throws<TimeoutException>(() => Run(client, file.Path, timings));

        Assert.That(failure.Message, Does.StartWith("The server did not confirm the upload"));
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void AStalledUploadWhichIgnoresTheCancelIsStoppedByClosingTheConnection()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new() { Hold = true, StopsWhenCancelled = false };

        Assert.Throws<TimeoutException>(() => Run(client, file.Path, ShortSendingIdle));

        Assert.That(client.AbortCalls, Is.EqualTo(1));
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }

    [Test]
    public void AFailingProgressReportStillStopsAndEndsTheUpload()
    {
        using TemporaryFile file = new();
        FakeSftpUploadClient client = new() { Hold = true };

        Assert.Throws<NotSupportedException>(() => Run(client, file.Path, progress: (_, _) => throw new NotSupportedException()));

        Assert.That(client.CancelCalls, Is.EqualTo(1));
        Assert.That(client.EndCalls, Is.EqualTo(1));
        file.AssertReleased();
    }
}
