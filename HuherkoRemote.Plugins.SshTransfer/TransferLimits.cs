using System;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>How long a connection and an upload may be silent.</summary>
internal static class TransferLimits
{
    private const double BytesPerGibibyte = 1024d * 1024 * 1024;

    /// <summary>The time between two keep-alive messages to the server.</summary>
    public static TimeSpan KeepAliveInterval { get; } = TimeSpan.FromSeconds(15);

    /// <summary>How long an upload may go without progress while there is still data to transfer.</summary>
    public static TimeSpan SendingIdle { get; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long the server may take to confirm an upload after all of its data has been transferred:
    /// 5 minutes and 2 more for each GiB of the file. The result is never longer than SSH.NET accepts
    /// as a timeout.
    /// </summary>
    public static TimeSpan Confirmation(long fileLength)
    {
        double milliseconds = (5 + 2 * (fileLength / BytesPerGibibyte)) * 60_000;
        return TimeSpan.FromMilliseconds(Math.Min(milliseconds, int.MaxValue));
    }
}
