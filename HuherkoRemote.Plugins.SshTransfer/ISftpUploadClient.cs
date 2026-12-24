using System;
using System.IO;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>The part of an SFTP client which <see cref="SftpUpload"/> needs.</summary>
internal interface ISftpUploadClient
{
    /// <summary>Starts an upload. Most failures are reported only by <see cref="EndUploadFile"/>.</summary>
    /// <param name="answerTimeout">
    /// How long the library may wait for an answer of the server, the confirmation of the last writes
    /// included.
    /// </param>
    IAsyncResult BeginUploadFile(Stream input, string path, TimeSpan answerTimeout);

    /// <summary>The number of bytes the server has confirmed so far.</summary>
    ulong GetUploadedBytes(IAsyncResult upload);

    /// <summary>
    /// Asks the upload to stop sending. An upload stopped this way ends without an error, so the caller
    /// must not take that as success.
    /// </summary>
    void CancelUpload(IAsyncResult upload);

    /// <summary>Waits for the upload to end and throws its error. Allowed once for each upload.</summary>
    void EndUploadFile(IAsyncResult upload);

    /// <summary>Closes the connection to stop an upload which does not react to <see cref="CancelUpload"/>.</summary>
    void Abort();
}
