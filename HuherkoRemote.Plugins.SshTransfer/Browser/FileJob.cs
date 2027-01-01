using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>What the UI shows while an operation runs. The operation writes it, the UI reads it now and then.</summary>
internal sealed class OperationProgress
{
    private readonly object _sync = new();
    private string _text = string.Empty;
    private long _done;
    private long _total;

    /// <summary>The file or folder which is worked on.</summary>
    public string Text
    {
        get
        {
            lock (_sync)
            {
                return _text;
            }
        }

        set
        {
            lock (_sync)
            {
                _text = value;
            }
        }
    }

    /// <summary>From 0 to less than 100, because the operation is still running.</summary>
    public int Percent
    {
        get
        {
            lock (_sync)
            {
                return TransferProgress.WhileRunning((ulong)_done, (ulong)_total);
            }
        }
    }

    public void Set(long done, long total)
    {
        lock (_sync)
        {
            _done = Math.Max(0, done);
            _total = Math.Max(0, total);
        }
    }
}

/// <summary>How an operation on several files ended.</summary>
internal sealed class OperationReport
{
    private const int MaxFailures = 100;

    private readonly List<string> _failures = [];

    /// <summary>How many files, or for a deletion files and folders, were processed.</summary>
    public int Done { get; set; }

    /// <summary>How many existing files the user wanted to keep.</summary>
    public int Skipped { get; set; }

    public int Failed { get; private set; }

    /// <summary>The first failures, each with the path and the reason.</summary>
    public IReadOnlyList<string> Failures => _failures;

    public void Fail(string path, string reason)
    {
        Failed++;
        if (_failures.Count < MaxFailures)
        {
            _failures.Add(DisplayText.Clean(path) + ": " + reason);
        }
    }
}

internal enum OverwriteAnswer
{
    Cancel,
    Skip,
    SkipAll,
    Overwrite,
    OverwriteAll,
}

/// <param name="Path">The existing file.</param>
internal sealed record OverwriteQuestion(string Path, long OldSize, DateTime? OldModified, long NewSize, DateTime? NewModified);

/// <summary>Asks before a file is replaced, and remembers an answer that was given for all files.</summary>
internal sealed class OverwriteChoice(Func<OverwriteQuestion, CancellationToken, OverwriteAnswer> ask)
{
    private bool? _forAll;

    /// <exception cref="OperationCanceledException">The user does not want to go on.</exception>
    public bool Allows(OverwriteQuestion question, CancellationToken cancellationToken)
    {
        if (_forAll is { } known)
        {
            return known;
        }

        OverwriteAnswer answer = ask(question, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        switch (answer)
        {
            case OverwriteAnswer.Skip:
                return false;
            case OverwriteAnswer.Overwrite:
                return true;
            case OverwriteAnswer.SkipAll:
                _forAll = false;
                return false;
            case OverwriteAnswer.OverwriteAll:
                _forAll = true;
                return true;
            default:
                throw new OperationCanceledException();
        }
    }
}

/// <summary>An operation on several files. One that fails does not stop the others while the server can be reached.</summary>
internal abstract class FileJob(IRemoteFiles files, BrowserTexts texts, OperationProgress progress, CancellationToken cancellationToken)
{
    /// <summary>A server can describe folders which never end, and each level needs some of the stack.</summary>
    private const int MaxDepth = 100;

    public OperationReport Report { get; } = new();

    protected IRemoteFiles Files { get; } = files;

    protected BrowserTexts Texts { get; } = texts;

    protected OperationProgress Progress { get; } = progress;

    protected CancellationToken Token { get; } = cancellationToken;

    /// <summary>Returns false, with the failure in the report, if the action failed and the operation can go on.</summary>
    protected bool Attempt(string path, Action action)
    {
        Token.ThrowIfCancellationRequested();
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !Token.IsCancellationRequested && Files.IsConnected)
        {
            Report.Fail(path, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Lists a folder which an entry of another listing described. If the server now gives another path for it,
    /// the folder was replaced by a link meanwhile, and what is behind the link does not belong to the operation.
    /// </summary>
    protected RemoteListing ListInside(RemoteEntry folder, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new IOException(Texts.TooDeep);
        }

        Progress.Text = folder.FullPath;
        RemoteListing listing = Files.List(folder.FullPath, Token);
        if (!string.Equals(listing.Path.TrimEnd('/'), folder.FullPath, StringComparison.Ordinal))
        {
            throw new IOException(Texts.IsLink);
        }

        if (listing.Unusable > 0)
        {
            Report.Fail(folder.FullPath, string.Format(Texts.UnusableNames, listing.Unusable));
        }

        return listing;
    }
}
