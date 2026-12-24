using System;
using System.Diagnostics;
using System.Globalization;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>
/// Notices an upload which has stopped. While there is data left to transfer, the limit applies to the
/// time without progress; after that it applies to the wait for the confirmation of the server.
/// </summary>
/// <param name="length">The number of bytes to transfer.</param>
internal sealed class TransferWatch(ulong length, TimeSpan sendingIdle, TimeSpan confirmation)
{
    private readonly Stopwatch _unchanged = Stopwatch.StartNew();
    private ulong _transferred;

    /// <summary>
    /// Takes the number of bytes transferred so far. Returns the reason to give the upload up, or null
    /// while the upload is within its limit.
    /// </summary>
    public TimeoutException? Check(ulong transferred)
    {
        if (transferred != _transferred)
        {
            _transferred = transferred;
            _unchanged.Restart();
        }

        bool allTransferred = _transferred >= length;
        TimeSpan limit = allTransferred ? confirmation : sendingIdle;
        if (_unchanged.Elapsed < limit)
        {
            return null;
        }

        string seconds = limit.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        return new TimeoutException(allTransferred
            ? $"The server did not confirm the upload within {seconds} s. The upload was given up."
            : $"No data was transferred for {seconds} s. The upload was given up.");
    }
}
