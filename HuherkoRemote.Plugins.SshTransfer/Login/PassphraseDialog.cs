using System.Drawing;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>Asks for the passphrase of a private key.</summary>
internal sealed class PassphraseDialog : Form
{
    private const int ContentWidth = 360;

    private readonly TextBox _passphrase = new() { UseSystemPasswordChar = true, Width = ContentWidth };

    public PassphraseDialog(string keyName, bool wasWrong, LoginTexts texts)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = texts.PassphraseTitle;

        FlowLayoutPanel content = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            Padding = new Padding(12),
            WrapContents = false,
        };
        string question = string.Format(texts.PassphraseQuestion, keyName);
        if (wasWrong)
        {
            content.Controls.Add(CreateText(texts.PassphraseWrong));
        }

        content.Controls.Add(CreateText(question));
        _passphrase.AccessibleName = question;
        content.Controls.Add(_passphrase);

        Button ok = new() { AutoSize = true, DialogResult = DialogResult.OK, Text = texts.Ok };
        Button cancel = new() { AutoSize = true, DialogResult = DialogResult.Cancel, Text = texts.Cancel };
        FlowLayoutPanel buttons = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        content.Controls.Add(buttons);
        Controls.Add(content);

        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = _passphrase;
        ResumeLayout(true);
    }

    public string Passphrase => _passphrase.Text;

    private static Label CreateText(string text) => new() { AutoSize = true, MaximumSize = new Size(ContentWidth, 0), Text = text, UseMnemonic = false };
}
