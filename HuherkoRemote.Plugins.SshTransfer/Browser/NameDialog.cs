using System.Drawing;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>Asks for the name of a file or folder on the server.</summary>
internal sealed class NameDialog : Form
{
    private readonly TextBox _name;

    public NameDialog(string caption, string name, BrowserTexts texts)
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
        Text = caption;

        FlowLayoutPanel content = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            Padding = new Padding(12),
            WrapContents = false,
        };
        _name = new TextBox { AccessibleName = caption, Text = name, Width = 360 };
        _name.SelectAll();
        content.Controls.Add(_name);

        Button ok = new() { AutoSize = true, DialogResult = DialogResult.OK, Text = texts.Ok };
        Button cancel = new() { AutoSize = true, DialogResult = DialogResult.Cancel, Text = texts.Cancel };
        FlowLayoutPanel buttons = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        content.Controls.Add(buttons);
        Controls.Add(content);

        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = _name;
        ResumeLayout(true);
    }

    public string EnteredName => _name.Text;
}
