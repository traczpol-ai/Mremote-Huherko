using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>
/// Behaves like the SCP upload of SSH.NET: it reads the stream, reports progress between the parts on
/// the calling thread and returns only after the server has answered.
/// </summary>
internal sealed class FakeScpUploadClient : IScpUploadClient
{
    private readonly ManualResetEventSlim _answer = new(false);
    private volatile bool _connected = true;
    private int _uploadCalls;
    private int _closeCalls;

    /// <summary>The progress reports. If empty, the whole file is reported once.</summary>
    public List<(ulong Transferred, ulong Total)> Steps { get; } = [];

    /// <summary>The server does not answer until the test or a close releases the upload.</summary>
    public bool Hold { get; set; }

    /// <summary>The error with which the upload ends.</summary>
    public Exception Result { get; set; }

    /// <summary>Whether closing the connection ends a waiting upload. SSH.NET often does not.</summary>
    public bool StopsWhenClosed { get; set; } = true;

    public Exception CloseError { get; set; }

    /// <summary>Runs on the upload thread after each progress report.</summary>
    public Action OnStep { get; set; }

    public bool IsConnected => _connected;

    public Exception ConnectionError { get; private set; }

    public int UploadCalls => Volatile.Read(ref _uploadCalls);

    public int CloseCalls => Volatile.Read(ref _closeCalls);

    public string Path { get; private set; }

    public long BytesRead { get; private set; }

    public Stream Source { get; private set; }

    public Thread UploadThread { get; private set; }

    // Read on the thread itself: a thread which has ended cannot be asked.
    public bool UploadedOnABackgroundThread { get; private set; }

    /// <summary>Set when the upload is waiting for the answer of the server.</summary>
    public ManualResetEventSlim Waiting { get; } = new(false);

    /// <summary>Set when the call of <see cref="Upload"/> has ended, one way or the other.</summary>
    public ManualResetEventSlim Ended { get; } = new(false);

    public void LoseConnection(Exception error)
    {
        ConnectionError = error;
        _connected = false;
    }

    public void Answer() => _answer.Set();

    public void Upload(Stream source, string path, Action<ulong, ulong> progress)
    {
        Interlocked.Increment(ref _uploadCalls);
        UploadThread = Thread.CurrentThread;
        UploadedOnABackgroundThread = Thread.CurrentThread.IsBackground;
        Source = source;
        Path = path;
        try
        {
            ulong total = (ulong)source.Length;
            byte[] buffer = new byte[16 * 1024];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                BytesRead += read;
            }

            List<(ulong, ulong)> steps = Steps.Count > 0 ? Steps : [(total, total)];
            foreach ((ulong transferred, ulong size) in steps)
            {
                progress(transferred, size);
                OnStep?.Invoke();
            }

            if (Hold)
            {
                Waiting.Set();
                if (!_answer.Wait(TimeSpan.FromSeconds(30)))
                {
                    throw new TimeoutException("The test did not release the upload.");
                }
            }

            if (Result is not null)
            {
                throw Result;
            }
        }
        finally
        {
            Ended.Set();
        }
    }

    public void Close()
    {
        Interlocked.Increment(ref _closeCalls);
        _connected = false;
        if (StopsWhenClosed)
        {
            Result ??= new IOException("The connection was closed.");
            _answer.Set();
        }

        if (CloseError is not null)
        {
            throw CloseError;
        }
    }
}

/// <summary>A transfer whose SCP upload runs the production lifecycle against a fake client.</summary>
internal sealed class FakeScpTransferService(string sourceFile, EventLog log = null) : ITransferService
{
    // The limits of a silent upload are long here, so that only the tests which shorten them meet them.
    public static ScpUploadTimings Timings { get; } = new(
        TimeSpan.FromMilliseconds(1),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromSeconds(20),
        _ => TimeSpan.FromSeconds(20));

    private readonly EventLog _log = log ?? new EventLog();

    public FakeScpUploadClient Scp { get; } = new();

    public Exception ConnectError { get; set; }

    public Exception DisconnectError { get; set; }

    public Exception DisposeError { get; set; }

    public List<string> Events => _log.Snapshot();

    public SshTransferProtocol Protocol => SshTransferProtocol.Scp;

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
        ScpUpload.Run(Scp, SourceFile, "/synthetic/file", progress, logDetail, cancellationToken, Timings);
        _log.Add($"uploaded:{Scp.Ended.IsSet}");
    }

    public void Disconnect()
    {
        _log.Add("disconnect");
        if (DisconnectError is not null)
        {
            throw DisconnectError;
        }
    }

    public void Dispose()
    {
        _log.Add("dispose");
        if (DisposeError is not null)
        {
            throw DisposeError;
        }
    }
}
