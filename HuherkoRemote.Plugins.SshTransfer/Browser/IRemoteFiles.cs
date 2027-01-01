using System;
using System.IO;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>
/// The files of a server. All members except <see cref="Abort"/> wait for the network, so none of them is
/// called on the UI thread, and only one at a time.
/// </summary>
internal interface IRemoteFiles : IDisposable
{
    bool IsConnected { get; }

    /// <summary>Lists a folder. Links in the path are followed, "." is the folder after signing in.</summary>
    RemoteListing List(string path, CancellationToken cancellationToken);

    void CreateDirectory(string path);

    /// <summary>Deletes a file, a link (never what it leads to) or an empty folder.</summary>
    void Delete(RemoteEntry entry);

    /// <summary>Renames the entry itself, also if it is a link.</summary>
    void Rename(RemoteEntry entry, string newPath);

    void Download(string path, Stream output, Action<long> progress, CancellationToken cancellationToken);

    /// <summary>Uploads a file and replaces the one at the path, if there is one.</summary>
    void Upload(string localFile, string path, Action<long> progress, CancellationToken cancellationToken);

    /// <summary>Closes the connection to end an operation which does not react. It may be called from any thread.</summary>
    void Abort();
}
