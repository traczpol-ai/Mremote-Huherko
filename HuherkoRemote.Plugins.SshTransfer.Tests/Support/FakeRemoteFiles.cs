using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Browser;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>
/// A server with its files in memory. Like OpenSSH it tells the path of a folder with all links resolved, and it
/// can be told to describe files that an honest server would not.
/// </summary>
internal sealed class FakeRemoteFiles : IRemoteFiles
{
    private sealed record Node(RemoteKind Kind, byte[] Content, string Target);

    private readonly SortedDictionary<string, Node> _nodes = new(StringComparer.Ordinal) { ["/"] = new Node(RemoteKind.Directory, [], null) };
    private readonly List<string> _calls = [];

    public static DateTime Modified { get; } = new(2026, 5, 4, 3, 2, 0, DateTimeKind.Utc);

    /// <summary>What a listing of the path contains in addition, whether it exists or not.</summary>
    public Dictionary<string, List<RemoteEntry>> Invented { get; } = [];

    /// <summary>Runs during a download, after the first half of the file.</summary>
    public Action<string, CancellationToken> DuringDownload { get; set; }

    /// <summary>Runs before an operation, which fails if this throws.</summary>
    public Action<string> Before { get; set; }

    public bool IsConnected { get; set; } = true;

    public int ThreadId { get; private set; }

    public ManualResetEventSlim Disposed { get; } = new(false);

    /// <summary>The changes and transfers in their order, as "delete /folder/file".</summary>
    public List<string> Calls
    {
        get
        {
            lock (_calls)
            {
                return _calls.ToList();
            }
        }
    }

    public IReadOnlyList<string> Paths => _nodes.Keys.Where(path => path != "/").ToList();

    public FakeRemoteFiles Folder(string path) => Add(path, new Node(RemoteKind.Directory, [], null));

    public FakeRemoteFiles File(string path, string content = "synthetic") => Add(path, new Node(RemoteKind.File, Encoding.UTF8.GetBytes(content), null));

    public FakeRemoteFiles Link(string path, string target) => Add(path, new Node(RemoteKind.Link, [], target));

    public FakeRemoteFiles Pipe(string path) => Add(path, new Node(RemoteKind.Other, [], null));

    public void Remove(string path) => _nodes.Remove(path);

    public string Content(string path) => Encoding.UTF8.GetString(_nodes[path].Content);

    /// <summary>The entry as a listing shows it now.</summary>
    public RemoteEntry Entry(string path) => ToEntry(path, _nodes[path]);

    public static RemoteEntry Invent(string folder, string name, RemoteKind kind = RemoteKind.File) =>
        new(name, folder.TrimEnd('/') + "/" + name, kind, 9, Modified, "rw-r--r--");

    public RemoteListing List(string path, CancellationToken cancellationToken)
    {
        Begin("list " + path, log: false);
        cancellationToken.ThrowIfCancellationRequested();
        string folder = Resolve(path == "." ? "/" : path);
        List<RemoteEntry> invented = Invented.GetValueOrDefault(folder) ?? [];
        if (!_nodes.TryGetValue(folder, out Node node) ? invented.Count == 0 : node.Kind != RemoteKind.Directory)
        {
            throw new IOException("No such folder: " + path);
        }

        return new RemoteListing(
            folder,
            _nodes.Where(pair => pair.Key != "/" && RemotePath.Parent(pair.Key) == folder).Select(pair => ToEntry(pair.Key, pair.Value)).Concat(invented).ToList(),
            0);
    }

    public void CreateDirectory(string path)
    {
        Begin("mkdir " + path);
        Folder(path);
    }

    public void Delete(RemoteEntry entry)
    {
        Begin("delete " + entry.FullPath);
        if (_nodes.Keys.Any(path => path.StartsWith(entry.FullPath + "/", StringComparison.Ordinal)))
        {
            throw new IOException("The folder is not empty.");
        }

        if (!_nodes.Remove(entry.FullPath))
        {
            throw new IOException("No such file: " + entry.FullPath);
        }
    }

    public void Rename(RemoteEntry entry, string newPath)
    {
        Begin($"rename {entry.FullPath} {newPath}");
        Node node = _nodes[entry.FullPath];
        _nodes.Remove(entry.FullPath);
        Add(newPath, node);
    }

    public void Download(string path, Stream output, Action<long> progress, CancellationToken cancellationToken)
    {
        Begin("download " + path);
        byte[] content = _nodes.TryGetValue(Resolve(path), out Node node) ? node.Content : Encoding.UTF8.GetBytes("invented!");
        int half = content.Length / 2;
        output.Write(content, 0, half);
        progress(half);
        DuringDownload?.Invoke(path, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        output.Write(content, half, content.Length - half);
        progress(content.Length);
    }

    public void Upload(string localFile, string path, Action<long> progress, CancellationToken cancellationToken)
    {
        Begin("upload " + path);
        cancellationToken.ThrowIfCancellationRequested();
        byte[] content = System.IO.File.ReadAllBytes(localFile);
        Add(Resolve(path), new Node(RemoteKind.File, content, null));
        progress(content.Length);
    }

    public void Abort() => IsConnected = false;

    public void Dispose()
    {
        IsConnected = false;
        Disposed.Set();
    }

    private static RemoteEntry ToEntry(string path, Node node) =>
        new(path[(path.LastIndexOf('/') + 1)..], path, node.Kind, node.Content.Length, Modified, "rw-r--r--");

    private FakeRemoteFiles Add(string path, Node node)
    {
        _nodes[path] = node;
        return this;
    }

    private void Begin(string call, bool log = true)
    {
        ThreadId = Environment.CurrentManagedThreadId;
        if (log)
        {
            lock (_calls)
            {
                _calls.Add(call);
            }
        }

        Before?.Invoke(call);
        if (!IsConnected)
        {
            throw new IOException("The connection was lost.");
        }
    }

    private string Resolve(string path)
    {
        string resolved = string.Empty;
        foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            resolved += "/" + part;
            if (_nodes.TryGetValue(resolved, out Node node) && node.Kind == RemoteKind.Link)
            {
                resolved = node.Target;
            }
        }

        return resolved.Length == 0 ? "/" : resolved;
    }
}

/// <summary>Answers for the user, and records what was asked.</summary>
internal sealed class FakeBrowserPrompts : IBrowserPrompts
{
    public bool DeleteAnswer { get; set; } = true;

    public string Name { get; set; }

    public string LocalFolder { get; set; }

    public IReadOnlyList<string> LocalFiles { get; set; } = [];

    public OverwriteAnswer Overwrite { get; set; } = OverwriteAnswer.Cancel;

    public List<OverwriteQuestion> Questions { get; } = [];

    public int DeleteQuestions { get; private set; }

    public bool ConfirmDelete(IReadOnlyList<RemoteEntry> entries)
    {
        DeleteQuestions++;
        return DeleteAnswer;
    }

    public string AskName(string caption, string name) => Name;

    public string PickLocalFolder(string caption) => LocalFolder;

    public IReadOnlyList<string> PickLocalFiles() => LocalFiles;

    public OverwriteAnswer AskOverwrite(OverwriteQuestion question, CancellationToken cancellationToken)
    {
        Questions.Add(question);
        return Overwrite;
    }
}

/// <summary>Links between local folders, which unlike symbolic links every user may make.</summary>
internal static class Junction
{
    public static void Create(string path, string target)
    {
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{path}\" \"{target}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        });
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (new DirectoryInfo(path).LinkTarget is null)
        {
            throw new IOException("The junction was not made.");
        }
    }
}
