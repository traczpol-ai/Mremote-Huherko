using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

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
        // For test servers only: whatever key the server presents is trusted for this one service.
        new(
            TestData.Endpoint(host, port),
            new SshLogin(user, password),
            Logins.Preparer(),
            protocol,
            sourceFile,
            destinationFile,
            new HostKeyConnector(new MemoryHostKeyStore(), new RecordingPrompt(HostKeyDecision.Trust), _ => { }));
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

/// <summary>The operation of <see cref="FakeSftpUploadClient"/>.</summary>
internal sealed class FakeUpload(Stream input) : IAsyncResult
{
    private readonly ManualResetEvent _completed = new(false);

    public Stream Input { get; } = input;

    public Exception Error { get; private set; }

    public bool IsCompleted => _completed.WaitOne(0);

    public WaitHandle AsyncWaitHandle => _completed;

    public object AsyncState => null;

    public bool CompletedSynchronously => false;

    public void Complete(Exception error = null)
    {
        if (!IsCompleted)
        {
            Error = error;
            _completed.Set();
        }
    }
}

/// <summary>
/// Behaves like SSH.NET: failures appear at the end of the operation, a cancelled upload ends without
/// an error, and each operation can be ended once.
/// </summary>
internal sealed class FakeSftpUploadClient : ISftpUploadClient
{
    private volatile FakeUpload _upload;
    private int _beginCalls;
    private int _endCalls;
    private int _abortCalls;
    private int _cancelCalls;
    private ulong _uploadedBytes;

    /// <summary>
    /// The byte counts reported one by one. After the last one the upload completes, and the count
    /// stays if it is held.
    /// </summary>
    public Queue<ulong> Steps { get; } = new();

    /// <summary>The upload does not complete until the test, a cancel or an abort completes it.</summary>
    public bool Hold { get; set; }

    public Exception BeginError { get; set; }

    /// <summary>The error with which the upload completes.</summary>
    public Exception Result { get; set; }

    public bool StopsWhenCancelled { get; set; } = true;

    public bool StopsWhenAborted { get; set; } = true;

    /// <summary>If set, EndUploadFile does not return before it is signalled.</summary>
    public ManualResetEventSlim EndGate { get; set; }

    public Action<FakeUpload> OnBegin { get; set; }

    public FakeUpload Upload => _upload;

    public int BeginCalls => Volatile.Read(ref _beginCalls);

    public int EndCalls => Volatile.Read(ref _endCalls);

    public int AbortCalls => Volatile.Read(ref _abortCalls);

    public int CancelCalls => Volatile.Read(ref _cancelCalls);

    /// <summary>The limit for the answers of the server given to the last upload.</summary>
    public TimeSpan AnswerTimeout { get; private set; }

    public IAsyncResult BeginUploadFile(Stream input, string path, TimeSpan answerTimeout)
    {
        Interlocked.Increment(ref _beginCalls);
        AnswerTimeout = answerTimeout;
        if (BeginError is not null)
        {
            throw BeginError;
        }

        FakeUpload upload = new(input);
        _upload = upload;
        OnBegin?.Invoke(upload);
        if (!Hold && Steps.Count == 0)
        {
            upload.Complete(Result);
        }

        return upload;
    }

    public ulong GetUploadedBytes(IAsyncResult upload)
    {
        if (Steps.Count == 0)
        {
            return _uploadedBytes;
        }

        _uploadedBytes = Steps.Dequeue();
        if (Steps.Count == 0 && !Hold)
        {
            ((FakeUpload)upload).Complete(Result);
        }

        return _uploadedBytes;
    }

    public void CancelUpload(IAsyncResult upload)
    {
        Interlocked.Increment(ref _cancelCalls);
        if (StopsWhenCancelled)
        {
            ((FakeUpload)upload).Complete();
        }
    }

    public void EndUploadFile(IAsyncResult upload)
    {
        if (Interlocked.Increment(ref _endCalls) > 1)
        {
            throw new ArgumentException("The operation has already been ended.");
        }

        FakeUpload fake = (FakeUpload)upload;
        if (!fake.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(20)))
        {
            throw new TimeoutException("EndUploadFile was called for an upload which never completes.");
        }

        if (EndGate is not null && !EndGate.Wait(TimeSpan.FromSeconds(20)))
        {
            throw new TimeoutException("The test did not release EndUploadFile.");
        }

        if (fake.Error is not null)
        {
            throw fake.Error;
        }
    }

    public void Abort()
    {
        Interlocked.Increment(ref _abortCalls);
        if (StopsWhenAborted)
        {
            _upload?.Complete(new ObjectDisposedException("SftpSession"));
        }
    }
}

/// <summary>A transfer whose SFTP upload runs the production lifecycle against a fake client.</summary>
internal sealed class FakeTransferService(
    string sourceFile,
    SshTransferProtocol protocol = SshTransferProtocol.Sftp,
    EventLog log = null) : ITransferService
{
    // The limits of a silent upload are long here, so that only the tests which shorten them meet them.
    public static SftpUploadTimings Timings { get; } = new(
        TimeSpan.FromMilliseconds(1),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromSeconds(30),
        _ => TimeSpan.FromSeconds(30));

    private readonly EventLog _log = log ?? new EventLog();

    public FakeSftpUploadClient Sftp { get; } = new();

    public Exception ConnectError { get; set; }

    public Exception DisconnectError { get; set; }

    /// <summary>What an SCP upload does.</summary>
    public Action<Action<ulong, ulong>, CancellationToken> Scp { get; set; }

    public List<string> Events => _log.Snapshot();

    public SshTransferProtocol Protocol { get; } = protocol;

    public string SourceFile { get; } = sourceFile;

    public void Connect(CancellationToken cancellationToken = default)
    {
        _log.Add("connect");
        if (ConnectError is not null)
        {
            throw ConnectError;
        }
    }

    public void Upload(Action<ulong, ulong> progress, Action<string> logDetail, CancellationToken cancellationToken)
    {
        _log.Add("upload");
        if (Protocol == SshTransferProtocol.Scp)
        {
            Scp?.Invoke(progress, cancellationToken);
            return;
        }

        SftpUpload.Run(Sftp, SourceFile, "/synthetic/file", progress, logDetail, cancellationToken, Timings);
    }

    public void Disconnect()
    {
        _log.Add("disconnect");
        if (DisconnectError is not null)
        {
            throw DisconnectError;
        }
    }

    public void Dispose() => _log.Add("dispose");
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
