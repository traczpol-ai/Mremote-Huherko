using System;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>One file transfer, as <see cref="TransferSession"/> drives it.</summary>
internal interface ITransferService : IDisposable
{
    SshTransferProtocol Protocol { get; }

    string SourceFile { get; }

    /// <summary>Connects. Do not call on the UI thread: a host key question needs it.</summary>
    void Connect(CancellationToken cancellationToken);

    /// <summary>
    /// Uploads the file and returns only after the server has confirmed it and the local file has been
    /// closed. It throws if the upload failed, and <see cref="OperationCanceledException"/> if it was
    /// cancelled.
    /// </summary>
    /// <param name="progress">Receives the transferred and the total number of bytes.</param>
    /// <param name="log">Receives details which belong in the log only.</param>
    /// <param name="cancellationToken">Stops the upload.</param>
    void Upload(Action<ulong, ulong> progress, Action<string> log, CancellationToken cancellationToken);

    void Disconnect();
}
