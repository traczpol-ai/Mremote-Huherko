using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>
/// Downloads files and folders into a local folder and never writes outside of it: a name which means anything
/// else than a new entry of its folder is refused, and a link in the local folder is not followed.
/// </summary>
internal sealed class DownloadJob(IRemoteFiles files, BrowserTexts texts, OverwriteChoice overwrite, OperationProgress progress, CancellationToken cancellationToken)
    : FileJob(files, texts, progress, cancellationToken)
{
    /// <summary>The ending of a file which is not complete yet.</summary>
    internal const string PartEnding = ".huherko-part";

    private long _total;
    private long _done;

    private sealed class Folder(RemoteEntry? entry, string path)
    {
        /// <summary>Null for the folder that the user chose.</summary>
        public RemoteEntry? Entry { get; } = entry;

        public string Path { get; } = path;

        public List<(RemoteEntry Entry, string Path)> Files { get; } = [];

        public List<Folder> Folders { get; } = [];
    }

    public OperationReport Run(IReadOnlyList<RemoteEntry> entries, string localFolder)
    {
        Folder root = new(null, Path.GetFullPath(localFolder));
        Plan(root, entries, depth: 0);
        Transfer(root);
        return Report;
    }

    /// <summary>Finds out what there is to download, so that the progress is that of the whole.</summary>
    private void Plan(Folder folder, IReadOnlyList<RemoteEntry> entries, int depth)
    {
        // Names which differ on the server can be the same file here.
        HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase);
        foreach (RemoteEntry entry in entries)
        {
            Token.ThrowIfCancellationRequested();

            // A link which the user picked is downloaded as the file it leads to.
            if (entry.Kind == RemoteKind.Other || (entry.Kind == RemoteKind.Link && depth > 0))
            {
                Report.Fail(entry.FullPath, entry.Kind == RemoteKind.Link ? Texts.IsLink : Texts.NotAFile);
                continue;
            }

            if (!LocalName.IsSafe(entry.Name))
            {
                Report.Fail(entry.FullPath, Texts.UnsafeName);
                continue;
            }

            if (!taken.Add(entry.Name))
            {
                Report.Fail(entry.FullPath, Texts.SameName);
                continue;
            }

            string path = LocalName.Combine(folder.Path, entry.Name);
            if (entry.Kind != RemoteKind.Directory)
            {
                folder.Files.Add((entry, path));
                _total += SizeOf(entry);
                continue;
            }

            Folder inner = new(entry, path);
            folder.Folders.Add(inner);
            Attempt(entry.FullPath, () => Plan(inner, ListInside(entry, depth + 1).Entries, depth + 1));
        }
    }

    private void Transfer(Folder folder)
    {
        // Without the folder there is no place for what is in it.
        if (folder.Entry is { } entry && !Attempt(entry.FullPath, () => EnsureFolder(folder.Path)))
        {
            return;
        }

        foreach ((RemoteEntry file, string path) in folder.Files)
        {
            Attempt(file.FullPath, () => Download(file, path));
            _done += SizeOf(file);
            Progress.Set(_done, _total);
        }

        foreach (Folder inner in folder.Folders)
        {
            Transfer(inner);
        }
    }

    private void EnsureFolder(string path)
    {
        DirectoryInfo folder = new(path);
        if (!folder.Exists)
        {
            folder.Create();
            return;
        }

        if (folder.LinkTarget is not null)
        {
            throw new IOException(Texts.LocalIsLink);
        }
    }

    private void Download(RemoteEntry entry, string path)
    {
        if (Directory.Exists(path))
        {
            throw new IOException(Texts.OtherKindExists);
        }

        FileInfo existing = new(path);
        bool replace = existing.Exists;
        if (replace && !overwrite.Allows(new OverwriteQuestion(path, existing.Length, existing.LastWriteTimeUtc, entry.Size, entry.Modified), Token))
        {
            Report.Skipped++;
            return;
        }

        // The existing file is replaced only by a complete one.
        string part = Path.Combine(Path.GetDirectoryName(path)!, Guid.NewGuid().ToString("N") + PartEnding);
        try
        {
            Progress.Text = entry.FullPath;
            using (FileStream output = new(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Files.Download(entry.FullPath, output, received => Progress.Set(_done + Math.Min(received, SizeOf(entry)), _total), Token);
            }

            Token.ThrowIfCancellationRequested();
            if (entry.Kind == RemoteKind.File && entry.Modified is { Year: >= 1980 and < 2100 } modified)
            {
                File.SetLastWriteTimeUtc(part, modified);
            }

            // Replaces a link itself, not the file it leads to. Without an answer for this file it fails if one appeared.
            File.Move(part, path, replace);
            Report.Done++;
        }
        catch
        {
            DeletePart(part);
            throw;
        }
    }

    private void DeletePart(string part)
    {
        try
        {
            File.Delete(part);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What stopped the download is more important than the rest it leaves behind.
            Report.Fail(part, ex.Message);
        }
    }

    // The size of a link is not the size of the file it leads to.
    private static long SizeOf(RemoteEntry entry) => entry.Kind == RemoteKind.File ? entry.Size : 0;
}
