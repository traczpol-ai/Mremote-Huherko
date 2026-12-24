using System;
using System.IO;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>The part of an SCP client which <see cref="ScpUpload"/> needs.</summary>
internal interface IScpUploadClient
{
    /// <summary>
    /// Sends <paramref name="source"/> and returns after the server has confirmed it. Failures are
    /// thrown. After the connection has been lost it may never return.
    /// </summary>
    /// <param name="progress">
    /// Receives, on the calling thread, the number of bytes handed to the connection and the length of
    /// the file. An exception thrown there ends the upload.
    /// </param>
    void Upload(Stream source, string path, Action<ulong, ulong> progress);

    bool IsConnected { get; }

    /// <summary>The last error of the connection, or null.</summary>
    Exception? ConnectionError { get; }

    /// <summary>Closes the connection. It may block while the other side does not respond.</summary>
    void Close();
}
