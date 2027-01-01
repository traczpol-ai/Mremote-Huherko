using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>Shows <see cref="PassphraseDialog"/> on the thread of the owning control, whichever thread asks.</summary>
internal sealed class WinFormsPassphrasePrompt(Control owner, LoginTexts texts) : IPassphrasePrompt
{
    public string? Ask(string keyName, bool wasWrong, CancellationToken cancellationToken)
    {
        if (!CanShow())
        {
            return null;
        }

        try
        {
            // The UI thread never waits for the thread of an operation, so this cannot deadlock.
            return owner.Invoke(() => Show(keyName, wasWrong, cancellationToken));
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidAsynchronousStateException)
        {
            // The control or its thread went away.
            return null;
        }
    }

    private bool CanShow() => owner is { IsDisposed: false, Disposing: false, IsHandleCreated: true };

    private string? Show(string keyName, bool wasWrong, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || !CanShow())
        {
            return null;
        }

        using PassphraseDialog dialog = new(keyName, wasWrong, texts);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Passphrase : null;
    }
}
