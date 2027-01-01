using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>
/// Deletes, renames and creates entries of a folder on the server. The folder is listed again first, because
/// what the user saw may have been replaced by something else.
/// </summary>
internal sealed class ChangeJob(IRemoteFiles files, BrowserTexts texts, OperationProgress progress, CancellationToken cancellationToken)
    : FileJob(files, texts, progress, cancellationToken)
{
    /// <summary>Deletes the entries, folders with everything in them. Of a link only the link is deleted.</summary>
    public OperationReport Delete(string folder, IReadOnlyList<RemoteEntry> entries)
    {
        RemoteListing listing = Files.List(folder, Token);
        foreach (RemoteEntry entry in entries)
        {
            Attempt(entry.FullPath, () => Delete(Current(listing, entry), depth: 0));
        }

        return Report;
    }

    public OperationReport Rename(string folder, RemoteEntry entry, string newName)
    {
        CheckName(newName);
        RemoteListing listing = Files.List(folder, Token);
        RemoteEntry current = Current(listing, entry);
        CheckFree(listing, newName);
        Files.Rename(current, RemotePath.Combine(listing.Path, newName));
        Report.Done++;
        return Report;
    }

    public OperationReport CreateFolder(string folder, string name)
    {
        CheckName(name);
        RemoteListing listing = Files.List(folder, Token);
        CheckFree(listing, name);
        Files.CreateDirectory(RemotePath.Combine(listing.Path, name));
        Report.Done++;
        return Report;
    }

    private void Delete(RemoteEntry entry, int depth)
    {
        if (entry.Kind == RemoteKind.Directory)
        {
            int failed = Report.Failed;
            foreach (RemoteEntry child in ListInside(entry, depth + 1).Entries)
            {
                Attempt(child.FullPath, () => Delete(child, depth + 1));
            }

            // The reason is in the report already, and the folder cannot be empty.
            if (Report.Failed > failed)
            {
                return;
            }
        }

        Token.ThrowIfCancellationRequested();
        Progress.Text = entry.FullPath;
        Files.Delete(entry);
        Report.Done++;
    }

    private RemoteEntry Current(RemoteListing listing, RemoteEntry seen)
    {
        RemoteEntry? current = listing.Entries.FirstOrDefault(entry => entry.Name == seen.Name);
        return current is not null && current.Kind == seen.Kind && current.FullPath == seen.FullPath
            ? current
            : throw new IOException(Texts.Changed);
    }

    private void CheckName(string name)
    {
        if (!RemotePath.IsName(name))
        {
            throw new IOException(Texts.InvalidName);
        }
    }

    // Some servers replace an existing file when another one is renamed to its name.
    private void CheckFree(RemoteListing listing, string name)
    {
        if (listing.Entries.Any(entry => entry.Name == name))
        {
            throw new IOException(Texts.NameExists);
        }
    }
}
