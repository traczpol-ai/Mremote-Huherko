using System;
using System.Collections.Generic;
using Renci.SshNet.Sftp;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

internal enum RemoteKind
{
    File,
    Directory,
    Link,

    /// <summary>A device, a pipe or a socket. Reading one can wait for ever.</summary>
    Other,
}

/// <summary>One entry of a folder on the server, described as it is itself: a link is not followed.</summary>
/// <param name="Name">The name within the folder. The server chose it, so it is not trusted.</param>
/// <param name="FullPath">The path of the folder, with its links resolved by the server, and the name.</param>
/// <param name="Size">The size in bytes, or 0 if the server did not say.</param>
/// <param name="Modified">The time of the last change in UTC, or null if the server did not say.</param>
/// <param name="Permissions">As "rwxr-xr-x".</param>
internal sealed record RemoteEntry(string Name, string FullPath, RemoteKind Kind, long Size, DateTime? Modified, string Permissions)
{
    /// <summary>What SSH.NET gave for the entry, or null in tests.</summary>
    public ISftpFile? Source { get; init; }
}

/// <summary>The content of a folder on the server.</summary>
/// <param name="Path">The path of the folder as the server writes it, with links resolved.</param>
/// <param name="Unusable">How many entries were left out because their names cannot be the name of a file.</param>
internal sealed record RemoteListing(string Path, IReadOnlyList<RemoteEntry> Entries, int Unusable);
