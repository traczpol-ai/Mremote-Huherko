using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>
/// <see cref="IRemoteFiles"/> on top of SSH.NET.
/// <para>
/// The methods of <see cref="SftpClient"/> that take a path first let the server resolve it, links included.
/// Deleting or renaming a link with them would change the file which the link leads to, and asking for the
/// attributes of a link would describe that file. Entries are therefore only taken from a listing of their
/// folder, and deleted and renamed through <see cref="ISftpFile"/>, which sends the path as it is.
/// </para>
/// </summary>
internal sealed class SshNetRemoteFiles(SftpClient client, Action<string> log) : IRemoteFiles
{
    /// <summary>A server can send entries without an end, and the window shows all of them.</summary>
    private const int MaxEntries = 100_000;

    private volatile bool _closed;

    public bool IsConnected => !_closed && client.IsConnected;

    public RemoteListing List(string path, CancellationToken cancellationToken) => Run(SecureTransferService.SftpAnswerTimeout, () =>
    {
        string folder = ResolvedPath(path);
        List<RemoteEntry> entries = [];
        int unusable = 0;
        foreach (ISftpFile file in client.ListDirectoryAsync(folder, cancellationToken).ToBlockingEnumerable(cancellationToken))
        {
            string name = file.Name;
            if (file.FullName == Join(folder, ".") || file.FullName == Join(folder, ".."))
            {
                continue;
            }

            // SSH.NET takes what follows the last slash as the name. The path shows whether there was another one.
            if (!RemotePath.IsName(name) || file.FullName != Join(folder, name))
            {
                unusable++;
                continue;
            }

            if (entries.Count == MaxEntries)
            {
                throw new IOException($"The folder has more than {MaxEntries} entries.");
            }

            entries.Add(ToEntry(file, name));
        }

        return new RemoteListing(folder, entries, unusable);
    });

    public void CreateDirectory(string path) => Run(SecureTransferService.SftpAnswerTimeout, () => client.CreateDirectory(path));

    public void Delete(RemoteEntry entry) => Run(SecureTransferService.SftpAnswerTimeout, () => SourceOf(entry).Delete());

    public void Rename(RemoteEntry entry, string newPath) => Run(SecureTransferService.SftpAnswerTimeout, () => SourceOf(entry).MoveTo(newPath));

    // Each answer of the server may take as long as an upload may go without progress.
    public void Download(string path, Stream output, Action<long> progress, CancellationToken cancellationToken) =>
        Run(TransferLimits.SendingIdle, () => client.DownloadFileAsync(path, output, new DownloadProgress(progress), cancellationToken).GetAwaiter().GetResult());

    public void Upload(string localFile, string path, Action<long> progress, CancellationToken cancellationToken) =>
        Run(SecureTransferService.SftpAnswerTimeout, () => SftpUpload.Run(
            new SshNetSftpUploadClient(client, Abort),
            localFile,
            path,
            (sent, _) => progress((long)sent),
            log,
            cancellationToken));

    public void Abort()
    {
        _closed = true;
        if (!SshNetSocket.TryClose(client, log))
        {
            client.Dispose();
        }
    }

    public void Dispose()
    {
        _closed = true;
        client.Dispose();
    }

    private static ISftpFile SourceOf(RemoteEntry entry) => entry.Source ?? throw new ArgumentException("The entry is not from a listing.", nameof(entry));

    private static string Join(string folder, string name) => folder.EndsWith('/') ? folder + name : folder + "/" + name;

    private string ResolvedPath(string path)
    {
        // Changing the folder is the public way to let the server resolve a path. It also fails for a file.
        client.ChangeDirectory(path);
        return client.WorkingDirectory;
    }

    private static RemoteEntry ToEntry(ISftpFile file, string name)
    {
        RemoteKind kind =
            file.IsSymbolicLink ? RemoteKind.Link :
            file.IsDirectory ? RemoteKind.Directory :
            file.IsSocket || file.IsNamedPipe || file.IsBlockDevice || file.IsCharacterDevice ? RemoteKind.Other :
            RemoteKind.File;
        DateTime modified = file.LastWriteTimeUtc;
        return new RemoteEntry(name, file.FullName, kind, Math.Max(0, file.Length), modified == DateTime.MinValue ? null : modified, PermissionsOf(file))
        {
            Source = file,
        };
    }

    private static string PermissionsOf(ISftpFile file) =>
        Letters(file.OwnerCanRead, file.OwnerCanWrite, file.OwnerCanExecute) +
        Letters(file.GroupCanRead, file.GroupCanWrite, file.GroupCanExecute) +
        Letters(file.OthersCanRead, file.OthersCanWrite, file.OthersCanExecute);

    private static string Letters(bool read, bool write, bool execute) =>
        (read ? "r" : "-") + (write ? "w" : "-") + (execute ? "x" : "-");

    private void Run(TimeSpan answerTimeout, Action operation) => Run(answerTimeout, () =>
    {
        operation();
        return true;
    });

    private T Run<T>(TimeSpan answerTimeout, Func<T> operation)
    {
        // An upload leaves its own limit behind.
        client.OperationTimeout = answerTimeout;
        try
        {
            return operation();
        }
        catch (Exception ex) when (ex is SshOperationTimeoutException or TimeoutException)
        {
            // The answer may still come and nothing waits for it. The next operation would most likely wait in vain too.
            Abort();
            throw;
        }
    }

    /// <summary>Reports on the thread of the transfer. <see cref="Progress{T}"/> would post each report elsewhere.</summary>
    private sealed class DownloadProgress(Action<long> report) : IProgress<DownloadFileProgressReport>
    {
        public void Report(DownloadFileProgressReport value) => report((long)value.TotalBytesDownloaded);
    }
}
