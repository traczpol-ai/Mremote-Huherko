using System;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>The progress bar value of a transfer, from 0 to <see cref="Complete"/>.</summary>
internal static class TransferProgress
{
    /// <summary>Shown only after the transfer has been confirmed as successful.</summary>
    public const int Complete = 100;

    /// <summary>
    /// The percentage of a transfer which has not ended yet. It stays below <see cref="Complete"/>,
    /// because all bytes being sent does not yet mean success. An empty file shows 0.
    /// </summary>
    public static int WhileRunning(ulong transferred, ulong total)
    {
        if (total == 0)
        {
            return 0;
        }

        // 128-bit arithmetic: transferred * 100 does not fit into 64 bits for very large values.
        UInt128 percent = (UInt128)Math.Min(transferred, total) * 100UL / total;
        return Math.Min((int)percent, Complete - 1);
    }
}
