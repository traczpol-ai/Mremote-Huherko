using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>Uploads local files and folders into a folder on the server. Links inside a local folder are left out.</summary>
internal sealed class UploadJob(IRemoteFiles files, BrowserTexts texts, OverwriteChoice overwrite, OperationProgress progress, CancellationToken cancellationToken)
    : FileJob(files, texts, progress, cancellationToken)
{
    private long _total;
    private long _done;

    private sealed class Folder(string name, string path)
    {
        public string Name { get; } = name;

        public string Path { get; } = path;

        public List<FileInfo> Files { get; } = [];

        public List<Folder> Folders { get; } = [];
    }

    public OperationReport Run(IReadOnlyList<string> localPaths, string remoteFolder)
    {
        Folder root = new(string.Empty, string.Empty);
        foreach (string path in localPaths)
        {
            Attempt(path, () => Plan(root, Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path)));
        }

        Transfer(root, Files.List(remoteFolder, Token));
        return Report;
    }

    private void Plan(Folder parent, FileSystemInfo item)
    {
        Token.ThrowIfCancellationRequested();
        if (item is FileInfo file)
        {
            _total += file.Length;
            parent.Files.Add(file);
            return;
        }

        Progress.Text = item.FullName;
        Folder folder = new(item.Name, item.FullName);
        parent.Folders.Add(folder);
        foreach (FileSystemInfo child in ((DirectoryInfo)item).EnumerateFileSystemInfos())
        {
            if (child.LinkTarget is not null)
            {
                Report.Fail(child.FullName, Texts.IsLink);
                continue;
            }

            Attempt(child.FullName, () => Plan(folder, child));
        }
    }

    private void Transfer(Folder folder, RemoteListing remote)
    {
        Dictionary<string, RemoteEntry> existing = new(StringComparer.Ordinal);
        foreach (RemoteEntry entry in remote.Entries)
        {
            existing[entry.Name] = entry;
        }

        foreach (FileInfo file in folder.Files)
        {
            Attempt(file.FullName, () => Upload(file, remote, existing));
            _done += file.Length;
            Progress.Set(_done, _total);
        }

        foreach (Folder inner in folder.Folders)
        {
            Attempt(inner.Path, () => Transfer(inner, EnsureFolder(inner, remote, existing)));
        }
    }

    private RemoteListing EnsureFolder(Folder folder, RemoteListing remote, Dictionary<string, RemoteEntry> existing)
    {
        string path = RemotePath.Combine(remote.Path, folder.Name);
        if (!existing.TryGetValue(folder.Name, out RemoteEntry? entry))
        {
            Files.CreateDirectory(path);
        }
        else if (entry.Kind != RemoteKind.Directory)
        {
            throw new IOException(entry.Kind == RemoteKind.Link ? Texts.IsLink : Texts.OtherKindExists);
        }

        return Files.List(path, Token);
    }

    private void Upload(FileInfo file, RemoteListing remote, Dictionary<string, RemoteEntry> existing)
    {
        // On some servers "a" and "A" are the same file. Asking once too often is better than replacing it.
        if ((existing.GetValueOrDefault(file.Name) ?? remote.Entries.FirstOrDefault(entry => entry.Name.Equals(file.Name, StringComparison.OrdinalIgnoreCase))) is { } old)
        {
            if (old.Kind is not (RemoteKind.File or RemoteKind.Link))
            {
                throw new IOException(Texts.OtherKindExists);
            }

            if (!overwrite.Allows(new OverwriteQuestion(old.FullPath, old.Size, old.Modified, file.Length, file.LastWriteTimeUtc), Token))
            {
                Report.Skipped++;
                return;
            }
        }

        Progress.Text = file.FullName;
        Files.Upload(file.FullName, RemotePath.Combine(remote.Path, file.Name), sent => Progress.Set(_done + sent, _total), Token);
        Report.Done++;
    }
}
