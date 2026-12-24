using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// Asks whether a host key is to be trusted. <see cref="DialogResult.Yes"/> means trust; anything
/// else means no. Cancel is the default button. A changed key additionally needs a check box.
/// </summary>
internal sealed class HostKeyDialog : Form
{
    private const int TextWidth = 540;
    private const int ValueWidth = 400;

    private readonly Func<string, string, string> _getString;

    public HostKeyDialog(HostKeyPromptRequest request, Func<string, string, string> getString)
    {
        ArgumentNullException.ThrowIfNull(request);
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        bool changed = request.IsChanged;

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
        Text = changed
            ? _getString("SshHostKeyChangedTitle", "WARNING: SSH host key has changed")
            : _getString("SshHostKeyNewTitle", "Unknown SSH host key");

        TableLayoutPanel table = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Padding = new Padding(12),
        };

        AddWide(table, CreateText(changed
            ? _getString("SshHostKeyChangedWarning", "The host key of this server differs from the saved key. Someone may be intercepting the connection (man-in-the-middle), or the server key was replaced. Do not continue unless the server administrator confirms the new fingerprint through an independent channel.")
            : _getString("SshHostKeyNewExplanation", "The identity of this server is not known yet. Compare the fingerprint below with the one given by the server administrator through an independent channel. Trust the key only if both are identical.")));

        AddRow(table, _getString("Host", "Host"), request.Endpoint.Host);
        AddRow(table, _getString("Port", "Port"), request.Endpoint.Port.ToString(CultureInfo.InvariantCulture));
        AddRow(table, _getString("SshHostKeyStatus", "Status"), changed ? "CHANGED" : "NEW");

        if (request.KnownKey is { } known)
        {
            AddRow(table, _getString("SshHostKeySavedAlgorithm", "Saved algorithm"), known.KeyType);
            AddRow(table, _getString("SshHostKeySavedFingerprint", "Saved fingerprint"), known.Fingerprint);
            AddRow(table, _getString("SshHostKeyNewAlgorithm", "New algorithm"), request.PresentedKey.KeyType);
            AddRow(table, _getString("SshHostKeyNewFingerprint", "New fingerprint"), request.PresentedKey.Fingerprint);
        }
        else
        {
            AddRow(table, _getString("SshHostKeyAlgorithm", "Algorithm"), request.PresentedKey.KeyType);
            AddRow(table, _getString("SshHostKeyFingerprint", "SHA-256 fingerprint"), request.PresentedKey.Fingerprint);
        }

        TrustButton = new Button
        {
            AutoSize = true,
            DialogResult = DialogResult.Yes,
            Text = changed
                ? _getString("SshHostKeyReplace", "Replace saved key and connect")
                : _getString("SshHostKeyTrust", "Trust and save"),
            UseMnemonic = false,
        };

        DismissButton = new Button
        {
            AutoSize = true,
            DialogResult = DialogResult.Cancel,
            Text = _getString("_Cancel", "Cancel"),
        };

        if (changed)
        {
            CheckBox verification = new()
            {
                AutoSize = true,
                MaximumSize = new Size(TextWidth, 0),
                Text = _getString("SshHostKeyVerified", "I have verified the new fingerprint with the server administrator"),
            };
            verification.CheckedChanged += (_, _) => TrustButton.Enabled = verification.Checked;
            TrustButton.Enabled = false;
            VerificationCheckBox = verification;
            AddWide(table, verification);
        }

        FlowLayoutPanel buttons = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            Anchor = AnchorStyles.Right,
        };
        buttons.Controls.Add(DismissButton);
        buttons.Controls.Add(TrustButton);
        AddWide(table, buttons);

        Controls.Add(table);

        // Enter and Escape both refuse the key.
        AcceptButton = DismissButton;
        CancelButton = DismissButton;
        ActiveControl = DismissButton;
        ResumeLayout(true);
    }

    internal Button TrustButton { get; }

    internal Button DismissButton { get; }

    internal CheckBox? VerificationCheckBox { get; }

    private static Label CreateText(string text) => new()
    {
        AutoSize = true,
        MaximumSize = new Size(TextWidth, 0),
        Margin = new Padding(3, 3, 3, 12),
        Text = text,
        UseMnemonic = false,
    };

    private static void AddWide(TableLayoutPanel table, Control control)
    {
        table.Controls.Add(control);
        table.SetColumnSpan(control, 2);
    }

    private static void AddRow(TableLayoutPanel table, string caption, string value)
    {
        table.Controls.Add(new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = caption + ":", UseMnemonic = false });

        // A read-only text box lets the user copy the value for comparison.
        table.Controls.Add(new TextBox { Anchor = AnchorStyles.Left, ReadOnly = true, Text = value, Width = ValueWidth });
    }
}
