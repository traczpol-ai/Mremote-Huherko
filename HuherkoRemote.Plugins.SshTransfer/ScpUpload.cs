using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>How long <see cref="ScpUpload"/> waits.</summary>
/// <param name="PollInterval">The time between two checks of the connection.</param>
/// <param name="ConnectionLostGrace">How long an upload may take to end by itself after the connection has been lost.</param>
/// <param name="CancelGrace">How long a stopped upload may take to end before the connection is closed.</param>
/// <param name="CloseWait">How long to wait for the upload to end after the connection has been closed.</param>
/// <param name="SendingIdle">How long an upload may go without progress while data is left.</param>
/// <param name="Confirmation">How long the server may take to confirm a file of the given length.</param>
internal sealed record ScpUploadTimings(
    TimeSpan PollInterval,
    TimeSpan ConnectionLostGrace,
    TimeSpan CancelGrace,
    TimeSpan CloseWait,
    TimeSpan SendingIdle,
    Func<long, TimeSpan> Confirmation)
{
    public static ScpUploadTimings Default { get; } = new(
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(5),
        TransferLimits.SendingIdle,
        TransferLimits.Confirmation);
}

/// <summary>
/// Runs one SCP upload from the opening of the local file to the end of the operation. The upload of
/// SSH.NET is synchronous and can wait for an answer of the server for ever, once the connection has
/// been lost or has fallen silent, so it runs on a thread of its own which this class can give up.
/// </summary>
internal static class ScpUpload
{
    /// <summary>
    /// Uploads <paramref name="sourceFile"/>. It returns only if the server has confirmed the upload
    /// and it was not cancelled. The local file is closed when this method returns or throws.
    /// </summary>
    /// <exception cref="OperationCanceledException">The upload was cancelled.</exception>
    /// <exception cref="IOException">The connection was lost and the upload did not end.</exception>
    /// <exception cref="TimeoutException">The upload stopped making progress.</exception>
    public static void Run(
        IScpUploadClient client,
        string sourceFile,
        string destinationFile,
        Action<ulong, ulong> progress,
        Action<string> log,
        CancellationToken cancellationToken,
        ScpUploadTimings? timings = null)
    {
        timings ??= ScpUploadTimings.Default;
        cancellationToken.ThrowIfCancellationRequested();

        using FileStream source = new(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Not disposed: an upload which is given up may still look at it.
        CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationToken stopToken = stop.Token;

        long handedOver = 0;

        // SSH.NET raises the progress between two parts of the file. Throwing there is the way to
        // stop an upload which is still sending.
        void Report(ulong transferred, ulong total)
        {
            stopToken.ThrowIfCancellationRequested();
            Interlocked.Exchange(ref handedOver, (long)transferred);
            progress(transferred, total);
        }

        TransferWatch watch = new((ulong)source.Length, timings.SendingIdle, timings.Confirmation(source.Length));

        Task upload = Task.Factory.StartNew(
            () => client.Upload(source, destinationFile, Report),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Exception? failure = WaitForEnd(
            client,
            upload,
            () => watch.Check((ulong)Interlocked.Read(ref handedOver)),
            timings,
            cancellationToken);

        if (cancellationToken.IsCancellationRequested)
        {
            Stop(client, upload, stop, timings, log);
            throw new OperationCanceledException("The SCP upload was cancelled.", cancellationToken);
        }

        if (failure is not null)
        {
            Stop(client, upload, stop, timings, log);
            throw failure;
        }

        // Throws the error of a failed upload.
        upload.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Waits until the upload ends or is cancelled and returns null. If neither happens although the
    /// connection has been lost for <see cref="ScpUploadTimings.ConnectionLostGrace"/>, or
    /// <paramref name="silence"/> finds the upload over its limit, the reason to give it up is returned.
    /// </summary>
    private static Exception? WaitForEnd(
        IScpUploadClient client,
        Task upload,
        Func<TimeoutException?> silence,
        ScpUploadTimings timings,
        CancellationToken cancellationToken)
    {
        WaitHandle[] handles = [((IAsyncResult)upload).AsyncWaitHandle, cancellationToken.WaitHandle];
        Stopwatch? lostFor = null;
        while (!upload.IsCompleted && !cancellationToken.IsCancellationRequested)
        {
            if (lostFor is null && !client.IsConnected)
            {
                lostFor = Stopwatch.StartNew();
            }

            Exception? reason = lostFor is not null && lostFor.Elapsed >= timings.ConnectionLostGrace
                ? new IOException("The connection was lost before the server confirmed the SCP upload.", client.ConnectionError)
                : silence();
            if (reason is not null)
            {
                // An upload which completed in the meantime is judged by its own result.
                return upload.IsCompleted ? null : reason;
            }

            WaitHandle.WaitAny(handles, timings.PollInterval);
        }

        return null;
    }

    /// <summary>
    /// Ends an upload whose result no longer matters. Nothing thrown here replaces the reason for
    /// stopping; it is logged instead.
    /// </summary>
    private static void Stop(IScpUploadClient client, Task upload, CancellationTokenSource stop, ScpUploadTimings timings, Action<string> log)
    {
        stop.Cancel();
        WaitHandle completed = ((IAsyncResult)upload).AsyncWaitHandle;
        if (!completed.WaitOne(timings.CancelGrace))
        {
            // Closing the connection may block on a dead network, so it runs on its own thread. A
            // thread of the pool could start too late when the pool is busy.
            _ = Task.Factory.StartNew(
                () => Close(client, log),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            if (!completed.WaitOne(timings.CloseWait))
            {
                // Nothing public in SSH.NET ends such an upload. Its thread stays blocked until the
                // application ends. The local file is closed by the caller all the same.
                log("The SCP upload did not stop in time and was given up.");
                _ = upload.ContinueWith(
                    task => LogEnd(task, log),
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default);
                return;
            }
        }

        LogEnd(upload, log);
    }

    private static void LogEnd(Task upload, Action<string> log)
    {
        if (upload.Exception?.GetBaseException() is Exception ex)
        {
            log($"The stopped SCP upload ended with: {ex.Message}");
        }
    }

    private static void Close(IScpUploadClient client, Action<string> log)
    {
        try
        {
            client.Close();
        }
        catch (Exception ex)
        {
            log($"Closing the SCP connection to stop the upload failed: {ex.Message}");
        }
    }
}
