using System;
using System.IO;
using System.Threading;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins.SshTransfer;

internal enum TransferState
{
    Idle,
    Connecting,
    Uploading,
    Completing,
    Succeeded,
    Failed,
    Cancelled,
}

/// <summary>What a <see cref="TransferSession"/> shows. Implementations accept calls from any thread.</summary>
internal interface ITransferView
{
    /// <param name="percent">From 0 to <see cref="TransferProgress.Complete"/>.</param>
    void ShowProgress(int percent);

    void SetTransferRunning(bool running);
}

/// <summary>
/// One transfer from connecting to the final message. On the transfer thread <see cref="Connect"/> is
/// called first and, if it succeeds, <see cref="Run"/>. Success is reported only after the upload has
/// ended without an error and the connection has been closed.
/// </summary>
internal sealed class TransferSession
{
    private readonly ITransferService _transfer;
    private readonly IMessageWriter _messages;
    private readonly ITransferView _view;
    private readonly string _connectFailedText;
    private readonly string _uploadFailedText;

    // Not disposed: Cancel may be called at any time, and the source holds no timer.
    private readonly CancellationTokenSource _cancellation = new();
    private volatile TransferState _state = TransferState.Idle;
    private volatile bool _uploading;
    private int _percent;

    public TransferSession(
        ITransferService transfer,
        IMessageWriter messages,
        ITransferView view,
        string connectFailedText,
        string uploadFailedText)
    {
        _transfer = transfer;
        _messages = messages;
        _view = view;
        _connectFailedText = connectFailedText;
        _uploadFailedText = uploadFailedText;
    }

    public TransferState State => _state;

    public bool IsFinished => _state is TransferState.Succeeded or TransferState.Failed or TransferState.Cancelled;

    private string FileName => Path.GetFileName(_transfer.SourceFile);

    /// <summary>
    /// Connects. On failure or cancellation the session is finished and this returns false.
    /// </summary>
    public bool Connect()
    {
        _view.SetTransferRunning(true);
        _view.ShowProgress(0);
        _state = TransferState.Connecting;
        try
        {
            _transfer.Connect(_cancellation.Token);
            _cancellation.Token.ThrowIfCancellationRequested();
            return true;
        }
        catch (Exception ex)
        {
            Close();
            if (ex is OperationCanceledException && _cancellation.IsCancellationRequested)
            {
                // Nothing was transferred and the transfer was abandoned: there is nothing to report.
                _state = TransferState.Cancelled;
            }
            else
            {
                _state = TransferState.Failed;
                _messages.Error(_connectFailedText + Environment.NewLine + Describe(ex));
            }

            _view.SetTransferRunning(false);
            return false;
        }
    }

    /// <summary>Uploads and reports the result. It does not throw because of the transfer.</summary>
    public void Run()
    {
        try
        {
            Exception? failure = Upload();
            _state = TransferState.Completing;
            Close();
            Report(failure);
        }
        finally
        {
            _view.SetTransferRunning(false);
        }
    }

    /// <summary>Asks the transfer to stop. It returns at once and may be called from any thread.</summary>
    public void Cancel() => _cancellation.Cancel();

    private Exception? Upload()
    {
        try
        {
            _state = TransferState.Uploading;
            _cancellation.Token.ThrowIfCancellationRequested();
            _messages.Info($"Transfer of {FileName} started.");
            _uploading = true;
            _transfer.Upload(ReportProgress, message => _messages.Warning(WithoutLocalDirectory(message), logOnly: true), _cancellation.Token);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
        finally
        {
            _uploading = false;
        }
    }

    private void ReportProgress(ulong transferred, ulong total)
    {
        // A report which arrives after the upload has ended must not change the result shown.
        if (!_uploading || _cancellation.IsCancellationRequested)
        {
            return;
        }

        int percent = TransferProgress.WhileRunning(transferred, total);
        if (percent <= _percent)
        {
            return;
        }

        _percent = percent;
        _view.ShowProgress(percent);
    }

    private void Report(Exception? failure)
    {
        if (failure is null)
        {
            _state = TransferState.Succeeded;
            _view.ShowProgress(TransferProgress.Complete);
            _messages.Info($"Transfer of {FileName} completed.");
        }
        else if (failure is OperationCanceledException && _cancellation.IsCancellationRequested)
        {
            _state = TransferState.Cancelled;
            _view.ShowProgress(0);
            _messages.Warning($"Transfer of {FileName} cancelled. The remote file may be incomplete.");
        }
        else
        {
            _state = TransferState.Failed;
            _view.ShowProgress(0);
            _messages.Error(_uploadFailedText + Environment.NewLine + Describe(failure) + Environment.NewLine + "The remote file may be missing or incomplete.");
        }
    }

    /// <summary>Closes the connection. A failure here is logged and does not change the result of the transfer.</summary>
    private void Close()
    {
        try
        {
            _transfer.Disconnect();
        }
        catch (Exception ex)
        {
            _messages.Warning($"Disconnecting after the transfer failed: {Describe(ex)}", logOnly: true);
        }

        try
        {
            _transfer.Dispose();
        }
        catch (Exception ex)
        {
            _messages.Warning($"Closing the connection after the transfer failed: {Describe(ex)}", logOnly: true);
        }
    }

    private string Describe(Exception exception) => WithoutLocalDirectory(exception.Message);

    /// <summary>Names the local file without its directory in a message.</summary>
    private string WithoutLocalDirectory(string message)
    {
        string source = _transfer.SourceFile;
        if (string.IsNullOrWhiteSpace(source))
        {
            return message;
        }

        return message
            .Replace(Path.GetFullPath(source), FileName, StringComparison.OrdinalIgnoreCase)
            .Replace(source, FileName, StringComparison.OrdinalIgnoreCase);
    }
}
