using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using mRemoteNG.PluginContracts;
using NUnit.Framework;

namespace mRemoteNG.Plugins.SshTransfer.Tests.Support;

/// <summary>Creates the production service, in one place for every test which needs it.</summary>
internal static class Services
{
    public static SecureTransferService Create(
        string host,
        int port,
        string user,
        string password,
        SshTransferProtocol protocol,
        string sourceFile,
        string destinationFile) =>
        new(host, user, password, port, protocol, sourceFile, destinationFile);
}

/// <summary>A file with random content in a directory of its own.</summary>
internal sealed class TemporaryFile : IDisposable
{
    private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "prnew13-" + Guid.NewGuid().ToString("N"));

    public TemporaryFile(long length = 1000)
    {
        Directory.CreateDirectory(_directory);
        Path = System.IO.Path.Combine(_directory, "source.bin");
        Length = length;
        using FileStream stream = new(Path, FileMode.CreateNew, FileAccess.Write);
        byte[] buffer = new byte[1024 * 1024];
        for (long left = length; left > 0; left -= buffer.Length)
        {
            RandomNumberGenerator.Fill(buffer);
            stream.Write(buffer, 0, (int)Math.Min(left, buffer.Length));
        }
    }

    public string Path { get; }

    public long Length { get; }

    public string DirectoryPath => _directory;

    public byte[] Sha256()
    {
        using FileStream stream = File.OpenRead(Path);
        return SHA256.HashData(stream);
    }

    /// <summary>True if no other handle to the file is open.</summary>
    public bool CanBeOpenedExclusively()
    {
        try
        {
            using FileStream stream = new(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Fails unless the file can at once be opened exclusively, renamed and deleted.</summary>
    public void AssertReleased()
    {
        Assert.That(CanBeOpenedExclusively(), Is.True, "A handle to the local file is still open.");
        string renamed = Path + ".renamed";
        File.Move(Path, renamed);
        File.Delete(renamed);
        Assert.That(File.Exists(renamed), Is.False);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_directory))
        {
            return;
        }

        try
        {
            foreach (string file in Directory.GetFiles(_directory))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TestContext.Out.WriteLine($"The temporary directory was not removed: {ex.Message}");
        }
    }
}

/// <summary>The order in which things happened, from any thread.</summary>
internal sealed class EventLog
{
    private readonly List<string> _events = [];

    public void Add(string entry)
    {
        lock (_events)
        {
            _events.Add(entry);
        }
    }

    public List<string> Snapshot()
    {
        lock (_events)
        {
            return _events.ToList();
        }
    }

    public int IndexOf(string start) => Snapshot().FindIndex(entry => entry.StartsWith(start, StringComparison.Ordinal));
}

internal sealed record RecordedMessage(string Kind, string Text, bool LogOnly);

internal sealed class RecordingMessages(EventLog log = null) : IMessageWriter
{
    private readonly List<RecordedMessage> _messages = [];

    /// <summary>Runs on the thread which writes a message, while it writes it.</summary>
    public Action<RecordedMessage> OnMessage { get; set; }

    public List<RecordedMessage> All
    {
        get
        {
            lock (_messages)
            {
                return _messages.ToList();
            }
        }
    }

    public int Completed => All.Count(message => message.Text.EndsWith(" completed.", StringComparison.Ordinal));

    public List<RecordedMessage> Errors => All.Where(message => message.Kind == "error").ToList();

    public void Info(string message, bool logOnly = false) => Add("info", message, logOnly);

    public void Warning(string message, bool logOnly = false) => Add("warning", message, logOnly);

    public void Error(string message, bool logOnly = false) => Add("error", message, logOnly);

    public void Exception(string message, Exception exception) => Add("exception", message + " " + exception, false);

    private void Add(string kind, string text, bool logOnly)
    {
        RecordedMessage message = new(kind, text, logOnly);
        lock (_messages)
        {
            _messages.Add(message);
        }

        log?.Add($"{kind}:{text}");
        OnMessage?.Invoke(message);
    }
}

internal sealed class RecordingView(EventLog log) : ITransferView
{
    private readonly List<int> _progress = [];

    public List<int> Progress
    {
        get
        {
            lock (_progress)
            {
                return _progress.ToList();
            }
        }
    }

    public void ShowProgress(int percent)
    {
        lock (_progress)
        {
            _progress.Add(percent);
        }

        log.Add($"progress:{percent}");
    }

    public void SetTransferRunning(bool running) => log.Add($"running:{running}");
}

/// <summary>A UI thread whose message queue runs only when the test says so.</summary>
internal sealed class QueueingSynchronizationContext : SynchronizationContext
{
    private readonly Queue<(SendOrPostCallback Callback, object State)> _queue = new();
    private int _posted;

    public Exception PostError { get; set; }

    public int Posted => Volatile.Read(ref _posted);

    public override void Post(SendOrPostCallback d, object state)
    {
        if (PostError is not null)
        {
            throw PostError;
        }

        lock (_queue)
        {
            _queue.Enqueue((d, state));
        }

        Interlocked.Increment(ref _posted);
    }

    // A transfer thread must never wait for the UI thread.
    public override void Send(SendOrPostCallback d, object state) => throw new NotSupportedException("Send is not allowed.");

    public override SynchronizationContext CreateCopy() => this;

    public void RunQueued()
    {
        while (true)
        {
            (SendOrPostCallback Callback, object State) item;
            lock (_queue)
            {
                if (_queue.Count == 0)
                {
                    return;
                }

                item = _queue.Dequeue();
            }

            item.Callback(item.State);
        }
    }
}

internal sealed class FakePluginContext(IMessageWriter messages) : IPluginContext, IPluginResources
{
    public IConnectionImportService Connections => throw new NotSupportedException();

    public IMessageWriter Messages { get; } = messages;

    public IPluginResources Resources => this;

    public Image GetImage(string resourceName) => null;

    public string GetString(string resourceName, string fallback) => fallback;
}
