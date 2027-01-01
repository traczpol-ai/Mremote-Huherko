using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>What the file browser asks the user. Null or an empty list means that the user does not want to go on.</summary>
internal interface IBrowserPrompts
{
    bool ConfirmDelete(IReadOnlyList<RemoteEntry> entries);

    string? AskName(string caption, string name);

    string? PickLocalFolder(string caption);

    IReadOnlyList<string> PickLocalFiles();

    /// <summary>Called on the thread of the operation.</summary>
    OverwriteAnswer AskOverwrite(OverwriteQuestion question, CancellationToken cancellationToken);
}

/// <summary>Asks with windows that belong to the control.</summary>
internal sealed class BrowserPrompts(Control owner, BrowserTexts texts) : IBrowserPrompts
{
    private const int MaxNames = 10;

    public bool ConfirmDelete(IReadOnlyList<RemoteEntry> entries)
    {
        IEnumerable<string> names = entries.Take(MaxNames).Select(entry => DisplayText.Clean(entry.Name));
        if (entries.Count > MaxNames)
        {
            names = names.Append(string.Format(texts.More, entries.Count - MaxNames));
        }

        string question = string.Format(texts.DeleteQuestion, entries.Count) + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, names);
        return MessageBox.Show(owner, question, texts.Delete, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    public string? AskName(string caption, string name)
    {
        using NameDialog dialog = new(caption, name, texts);
        return dialog.ShowDialog(owner) == DialogResult.OK && dialog.EnteredName.Length > 0 ? dialog.EnteredName : null;
    }

    public string? PickLocalFolder(string caption)
    {
        using FolderBrowserDialog dialog = new() { Description = caption, UseDescriptionForTitle = true };
        return dialog.ShowDialog(owner) == DialogResult.OK && dialog.SelectedPath.Length > 0 ? dialog.SelectedPath : null;
    }

    public IReadOnlyList<string> PickLocalFiles()
    {
        using OpenFileDialog dialog = new() { CheckFileExists = true, Filter = "*.*|*.*", Multiselect = true, RestoreDirectory = true, Title = texts.UploadFiles };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileNames : [];
    }

    public OverwriteAnswer AskOverwrite(OverwriteQuestion question, CancellationToken cancellationToken)
    {
        if (!CanShow())
        {
            return OverwriteAnswer.Cancel;
        }

        try
        {
            // The UI thread never waits for an operation, so this cannot deadlock.
            return owner.Invoke<OverwriteAnswer>(() =>
            {
                if (cancellationToken.IsCancellationRequested || !CanShow())
                {
                    return OverwriteAnswer.Cancel;
                }

                using OverwriteDialog dialog = new(question, texts);
                dialog.ShowDialog(owner);
                return dialog.Answer;
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidAsynchronousStateException)
        {
            // The control or its thread went away.
            return OverwriteAnswer.Cancel;
        }
    }

    private bool CanShow() => owner is { IsDisposed: false, Disposing: false, IsHandleCreated: true };
}
