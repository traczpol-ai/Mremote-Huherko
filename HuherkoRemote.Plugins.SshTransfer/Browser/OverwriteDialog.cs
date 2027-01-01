using System.Drawing;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>Asks whether a file is to be replaced. Enter keeps the file, Escape ends the operation.</summary>
internal sealed class OverwriteDialog : Form
{
    private const int TextWidth = 480;

    public OverwriteDialog(OverwriteQuestion question, BrowserTexts texts)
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
        Text = texts.OverwriteTitle;

        FlowLayoutPanel content = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            Padding = new Padding(12),
            WrapContents = false,
        };
        content.Controls.Add(CreateText(texts.OverwriteText));
        content.Controls.Add(CreateText(DisplayText.Clean(question.Path)));
        content.Controls.Add(CreateText($"{texts.ExistingFile}: {DisplayText.Size(question.OldSize)}, {DisplayText.Time(question.OldModified)}"));
        content.Controls.Add(CreateText($"{texts.NewFile}: {DisplayText.Size(question.NewSize)}, {DisplayText.Time(question.NewModified)}"));

        FlowLayoutPanel buttons = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };
        buttons.Controls.Add(CreateButton(texts.Overwrite, OverwriteAnswer.Overwrite));
        buttons.Controls.Add(CreateButton(texts.OverwriteAll, OverwriteAnswer.OverwriteAll));
        Button skip = CreateButton(texts.Skip, OverwriteAnswer.Skip);
        buttons.Controls.Add(skip);
        buttons.Controls.Add(CreateButton(texts.SkipAll, OverwriteAnswer.SkipAll));
        Button cancel = CreateButton(texts.Cancel, OverwriteAnswer.Cancel);
        buttons.Controls.Add(cancel);
        content.Controls.Add(buttons);
        Controls.Add(content);

        AcceptButton = skip;
        CancelButton = cancel;
        ActiveControl = skip;
        ResumeLayout(true);
    }

    /// <summary>Closing the window in another way ends the operation too.</summary>
    public OverwriteAnswer Answer { get; private set; } = OverwriteAnswer.Cancel;

    private static Label CreateText(string text) => new()
    {
        AutoSize = true,
        Margin = new Padding(3, 3, 3, 9),
        MaximumSize = new Size(TextWidth, 0),
        Text = text,
        UseMnemonic = false,
    };

    private Button CreateButton(string text, OverwriteAnswer answer)
    {
        Button button = new()
        {
            AutoSize = true,
            DialogResult = answer == OverwriteAnswer.Cancel ? DialogResult.Cancel : DialogResult.OK,
            Text = text,
        };
        button.Click += (_, _) => Answer = answer;
        return button;
    }
}
