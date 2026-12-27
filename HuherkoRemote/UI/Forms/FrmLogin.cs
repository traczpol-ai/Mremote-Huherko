// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Forms
{
    /// <summary>Asks for the login of the user for a server, which never gets into the list of connections.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FrmLogin : Form
    {
        private const int TextWidth = 400;

        internal readonly HuherkoTextBox txtUsername = new() { Dock = DockStyle.Fill, AccessibleName = Language.Username };
        internal readonly HuherkoTextBox txtDomain = new() { Dock = DockStyle.Fill, AccessibleName = Language.Domain };
        internal readonly HuherkoTextBox txtPassword = new() { Dock = DockStyle.Fill, AccessibleName = Language.Password, UseSystemPasswordChar = true };
        internal readonly HuherkoCheckBox chkRemember = new() { AutoSize = true, Margin = new Padding(3, 9, 3, 3), Text = Language.PersonalLoginRemember };

        public FrmLogin(LoginQuestion question)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            Text = question.Title;
            AccessibleDescription = question.Text;

            txtUsername.Text = question.Suggested.Username;
            txtDomain.Text = question.Suggested.Domain;
            txtPassword.Text = question.Suggested.Password;
            chkRemember.Visible = question.CanRemember;

            HuherkoButton ok = new() { Text = Language._Ok, DialogResult = DialogResult.OK, Size = new Size(88, 26) };
            HuherkoButton cancel = new() { Text = Language._Cancel, DialogResult = DialogResult.Cancel, Size = new Size(88, 26) };
            AcceptButton = ok;
            CancelButton = cancel;
            FlowLayoutPanel buttons = new()
            {
                Anchor = AnchorStyles.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(3, 12, 3, 3), WrapContents = false
            };
            buttons.Controls.AddRange([ok, cancel]);

            TableLayoutPanel layout = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            AddRow(NewText(question.Text), null);
            AddRow(NewLabel(Language.Username), txtUsername);
            AddRow(NewLabel(Language.Domain), txtDomain);
            AddRow(NewLabel(Language.Password), txtPassword);
            if (question.CanRemember) AddRow(chkRemember, null);
            AddRow(NewText(question.CanRemember ? Language.PersonalLoginRememberHelp : Language.PersonalLoginStoredHelp), null);
            AddRow(buttons, null);
            Controls.Add(layout);

            ApplyTheme();
            ResumeLayout(false);
            PerformLayout();
            return;

            void AddRow(Control left, Control right)
            {
                int row = layout.RowCount++;
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.Controls.Add(left, 0, row);
                if (right != null) layout.Controls.Add(right, 1, row);
                else layout.SetColumnSpan(left, 2);
            }

            static Label NewLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

            // An & in the name of a connection is no shortcut.
            static Label NewText(string text) => new()
            {
                Text = text, AutoSize = true, Margin = new Padding(3, 3, 3, 9), MaximumSize = new Size(TextWidth, 0), MinimumSize = new Size(TextWidth, 0), UseMnemonic = false
            };
        }

        public LoginAnswer GetAnswer() => new(
            new PersonalLogin(txtUsername.Text.Trim(), txtDomain.Text.Trim(), txtPassword.Text), chkRemember.Checked);

        // Apply the dark/light title bar before the window is shown to avoid a white flash.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            (txtUsername.TextLength == 0 ? txtUsername : txtPassword).Focus();
        }

        private void ApplyTheme()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            if (!themeManager.ActiveAndExtended) return;
            // The labels and panels take the colors of the window.
            BackColor = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
            ForeColor = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
        }
    }
}
