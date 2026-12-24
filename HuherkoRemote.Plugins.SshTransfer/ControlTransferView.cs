using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>
/// Shows a transfer on the controls of <see cref="SshTransferControl"/>. Create it on the UI thread.
/// Calls from other threads are posted to that thread and never wait for it; calls for a control which
/// has been closed are ignored.
/// </summary>
internal sealed class ControlTransferView : ITransferView
{
    private readonly Control _owner;
    private readonly ProgressBar _progressBar;
    private readonly Button _transferButton;
    private readonly SynchronizationContext _uiContext;
    private readonly int _uiThreadId = Environment.CurrentManagedThreadId;

    public ControlTransferView(Control owner, ProgressBar progressBar, Button transferButton, SynchronizationContext uiContext)
    {
        _owner = owner;
        _progressBar = progressBar;
        _transferButton = transferButton;
        _uiContext = uiContext;
    }

    public void ShowProgress(int percent) => OnUiThread(() =>
    {
        _progressBar.Maximum = TransferProgress.Complete;
        _progressBar.Value = Math.Clamp(percent, 0, TransferProgress.Complete);
    });

    public void SetTransferRunning(bool running) => OnUiThread(() => _transferButton.Enabled = !running);

    private void OnUiThread(Action update)
    {
        if (Environment.CurrentManagedThreadId == _uiThreadId)
        {
            Apply(update);
            return;
        }

        try
        {
            _uiContext.Post(_ => Apply(update), null);
        }
        catch (InvalidOperationException ex)
        {
            // The UI thread is shutting down, so there is nothing left to show.
            Trace.WriteLine($"SshTransfer: a UI update was dropped: {ex.Message}");
        }
    }

    private void Apply(Action update)
    {
        if (_owner.IsDisposed || _owner.Disposing)
        {
            return;
        }

        update();
    }
}
