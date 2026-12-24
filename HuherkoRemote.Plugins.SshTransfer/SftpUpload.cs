using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>How long <see cref="SftpUpload"/> waits.</summary>
/// <param name="PollInterval">The time between two progress reports.</param>
/// <param name="CancelGrace">How long a cancelled upload may take to stop before the connection is closed.</param>
/// <param name="AbortWait">How long to wait for the upload to end after the connection has been closed.</param>
/// <param name="SendingIdle">How long an upload may go without a confirmed write while data is left.</param>
/// <param name="Confirmation">How long the server may take to finish a file of the given length.</param>
internal sealed record SftpUploadTimings(
    TimeSpan PollInterval,
    TimeSpan CancelGrace,
    TimeSpan AbortWait,
    TimeSpan SendingIdle,
    Func<long, TimeSpan> Confirmation)
{
    public static SftpUploadTimings Default { get; } = new(
        TimeSpan.FromMilliseconds(50),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(5),
        TransferLimits.SendingIdle,
        TransferLimits.Confirmation);
}

/// <summary>Runs one SFTP upload from the opening of the local file to the end of the operation.</summary>
internal static class SftpUpload
{
    /// <summary>
    /// Uploads <paramref name="sourceFile"/>. It returns only if the upload ended without an error and
    /// was not cancelled. The local file is closed when this method returns or throws.
    /// </summary>
    /// <exception cref="OperationCanceledException">The upload was cancelled.</exception>
    /// <exception cref="TimeoutException">The upload stopped making progress.</exception>
    public static void Run(
        ISftpUploadClient client,
        string sourceFile,
        string destinationFile,
        Action<ulong, ulong> progress,
        Action<string> log,
        CancellationToken cancellationToken,
        SftpUploadTimings? timings = null)
    {
        timings ??= SftpUploadTimings.Default;
        cancellationToken.ThrowIfCancellationRequested();

        using FileStream source = new(sourceFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        ulong total = (ulong)source.Length;
        TimeSpan confirmation = timings.Confirmation(source.Length);
        IAsyncResult upload = client.BeginUploadFile(source, destinationFile, confirmation);
        TransferWatch watch = new(total, timings.SendingIdle, confirmation);
        TimeoutException? silence = null;

        // From here on the operation has to be ended, on every path.
        try
        {
            WaitHandle[] handles = [upload.AsyncWaitHandle, cancellationToken.WaitHandle];
            while (!upload.IsCompleted && !cancellationToken.IsCancellationRequested)
            {
                ulong confirmed = client.GetUploadedBytes(upload);
                progress(confirmed, total);
                silence = watch.Check(confirmed);
                if (silence is not null)
                {
                    break;
                }

                WaitHandle.WaitAny(handles, timings.PollInterval);
            }
        }
        catch
        {
            StopAndEnd(client, upload, timings, log);
            throw;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            StopAndEnd(client, upload, timings, log);
            throw new OperationCanceledException("The SFTP upload was cancelled.", cancellationToken);
        }

        // An upload which completed in the meantime is judged by its own result.
        if (silence is not null && !upload.IsCompleted)
        {
            StopAndEnd(client, upload, timings, log);
            throw silence;
        }

        // Throws the error of a failed upload. Without this call the error is never seen.
        client.EndUploadFile(upload);
    }

    /// <summary>
    /// Stops an upload whose result no longer matters and ends it. Nothing thrown here replaces the
    /// reason for stopping; it is logged instead.
    /// </summary>
    private static void StopAndEnd(ISftpUploadClient client, IAsyncResult upload, SftpUploadTimings timings, Action<string> log)
    {
        client.CancelUpload(upload);
        WaitHandle completed = upload.AsyncWaitHandle;
        if (!completed.WaitOne(timings.CancelGrace))
        {
            // The library cannot interrupt a pending request. Closing the connection can, but that
            // may block on a dead network, so it runs on its own thread.
            _ = Task.Run(() => Abort(client, log));
            if (!completed.WaitOne(timings.AbortWait))
            {
                log("The SFTP upload did not stop in time. It is ended when the library completes it.");
                ThreadPool.RegisterWaitForSingleObject(completed, (_, _) => End(client, upload, log), null, Timeout.Infinite, executeOnlyOnce: true);
                return;
            }
        }

        End(client, upload, log);
    }

    private static void Abort(ISftpUploadClient client, Action<string> log)
    {
        try
        {
            client.Abort();
        }
        catch (Exception ex)
        {
            log($"Closing the SFTP connection to stop the upload failed: {ex.Message}");
        }
    }

    private static void End(ISftpUploadClient client, IAsyncResult upload, Action<string> log)
    {
        try
        {
            client.EndUploadFile(upload);
        }
        catch (Exception ex)
        {
            log($"The stopped SFTP upload ended with: {ex.Message}");
        }
    }
}
