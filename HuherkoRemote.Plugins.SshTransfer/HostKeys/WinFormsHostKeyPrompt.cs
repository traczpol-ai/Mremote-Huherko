using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// Shows the host key dialog on the thread of the owning control. If that is not possible,
/// the answer is <see cref="HostKeyDecision.NoInteractiveUi"/> and the key is not trusted.
/// </summary>
internal sealed class WinFormsHostKeyPrompt : IHostKeyPrompt
{
    private readonly Control _owner;
    private readonly Func<string, string, string> _getString;
    private readonly Func<bool> _isUserInteractive;

    public WinFormsHostKeyPrompt(Control owner, Func<string, string, string> getString, Func<bool>? isUserInteractive = null)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        _isUserInteractive = isUserInteractive ?? (() => Environment.UserInteractive);
    }

    public HostKeyDecision Confirm(HostKeyPromptRequest request, CancellationToken cancellationToken)
    {
        if (!_isUserInteractive() || !CanShow())
        {
            return HostKeyDecision.NoInteractiveUi;
        }

        try
        {
            if (_owner.InvokeRequired)
            {
                // The UI thread never waits for the transfer thread, so this cannot deadlock.
                return _owner.Invoke<HostKeyDecision>(() => ShowQuestion(request, cancellationToken));
            }

            return ShowQuestion(request, cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidAsynchronousStateException)
        {
            // The control or its thread went away.
            return HostKeyDecision.NoInteractiveUi;
        }
    }

    private bool CanShow() => _owner is { IsDisposed: false, Disposing: false, IsHandleCreated: true };

    private HostKeyDecision ShowQuestion(HostKeyPromptRequest request, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return HostKeyDecision.Reject;
        }

        if (!CanShow())
        {
            return HostKeyDecision.NoInteractiveUi;
        }

        using HostKeyDialog dialog = new(request, _getString);
        return dialog.ShowDialog(_owner) == DialogResult.Yes ? HostKeyDecision.Trust : HostKeyDecision.Reject;
    }
}
