// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Drawing;
using System.Media;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Dialogs
{
    [SupportedOSPlatform("windows")]
    internal sealed class TaskPromptForm : Form
    {
        private const int TextWidth = 400;

        private readonly HuherkoCheckBox _checkBox;
        private readonly TaskPrompt _prompt;

        public TaskPromptForm(TaskPrompt prompt)
        {
            _prompt = prompt;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = prompt.Title;
            // What a screen reader says when the window opens
            AccessibleDescription = $"{prompt.Instruction} {prompt.Content}".Trim();

            FlowLayoutPanel texts = Column();
            texts.Controls.Add(CreateLabel(prompt.Instruction, new Font(Font.FontFamily, 12F)));
            if (!string.IsNullOrEmpty(prompt.Content))
                texts.Controls.Add(CreateLabel(prompt.Content, Font));
            for (int index = 0; index < prompt.Commands.Count; index++)
                texts.Controls.Add(CreateCommand(prompt.Commands[index], index));
            if (!string.IsNullOrEmpty(prompt.Details))
                AddDetails(texts);
            if (!string.IsNullOrEmpty(prompt.CheckBox))
            {
                _checkBox = new HuherkoCheckBox { AutoSize = true, Margin = new Padding(3, 12, 3, 3), Text = prompt.CheckBox };
                texts.Controls.Add(_checkBox);
            }

            TableLayoutPanel layout = new()
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(12)
            };
            layout.Controls.Add(new PictureBox { Image = Picture()?.ToBitmap(), Margin = new Padding(3, 6, 9, 3), Size = new Size(32, 32), SizeMode = PictureBoxSizeMode.Zoom }, 0, 0);
            layout.Controls.Add(texts, 1, 0);
            if (prompt.Commands.Count == 0)
            {
                FlowLayoutPanel buttons = CreateButtons();
                layout.Controls.Add(buttons, 0, 1);
                layout.SetColumnSpan(buttons, 2);
            }

            Controls.Add(layout);
            ApplyTheme();
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>What was chosen. Until then, what closing the window means.</summary>
        public TaskAnswer GetAnswer() => new(Button, Command, _checkBox?.Checked == true);

        private DialogResult Button { get; set; } = DialogResult.Cancel;

        private int Command { get; set; } = -1;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            (AcceptButton as Control)?.Focus();
            Sound()?.Play();
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
            Close();
            return true;
        }

        private static FlowLayoutPanel Column() => new()
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false
        };

        private static Label CreateLabel(string text, Font font) => new()
        {
            AutoSize = true, Font = font, Margin = new Padding(3, 3, 3, 9), MaximumSize = new Size(TextWidth, 0), Text = text,
            // An & in the name of a connection is no shortcut.
            UseMnemonic = false
        };

        private HuherkoButton CreateCommand(string text, int index)
        {
            int width = Math.Max(TextWidth, TextRenderer.MeasureText(text, Font).Width + 24);
            HuherkoButton button = new() { Name = $"command{index}", Margin = new Padding(3, 3, 3, 6), Size = new Size(width, 36), Text = text };
            button.Click += (_, _) => Choose(DialogResult.OK, index);
            AcceptButton ??= button;
            return button;
        }

        private FlowLayoutPanel CreateButtons()
        {
            (string Text, DialogResult Result)[] choices = _prompt.Buttons switch
            {
                MessageBoxButtons.OK => [(Language._Ok, DialogResult.OK)],
                MessageBoxButtons.OKCancel => [(Language._Ok, DialogResult.OK), (Language._Cancel, DialogResult.Cancel)],
                MessageBoxButtons.YesNo => [(Language.Yes, DialogResult.Yes), (Language.No, DialogResult.No)],
                MessageBoxButtons.YesNoCancel =>
                    [(Language.Yes, DialogResult.Yes), (Language.No, DialogResult.No), (Language._Cancel, DialogResult.Cancel)],
                _ => throw new NotSupportedException($"A prompt has no buttons for {_prompt.Buttons}.")
            };
            Button = choices[^1].Result;

            FlowLayoutPanel buttons = new()
            {
                Anchor = AnchorStyles.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(3, 12, 3, 3), WrapContents = false
            };
            foreach ((string text, DialogResult result) in choices)
            {
                HuherkoButton button = new() { Size = new Size(88, 26), Text = text };
                button.Click += (_, _) => Choose(result, -1);
                buttons.Controls.Add(button);
                if (AcceptButton == null || (_prompt.IsNoDefault && result == DialogResult.No))
                    AcceptButton = button;
            }

            return buttons;
        }

        private void AddDetails(FlowLayoutPanel texts)
        {
            HuherkoTextBox details = new()
            {
                AccessibleName = Language.Details, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Size = new Size(TextWidth, 110), Text = _prompt.Details, Visible = false
            };
            HuherkoButton toggle = new() { Margin = new Padding(3, 6, 3, 3), Size = new Size(88, 26), Text = Language.Details };
            toggle.Click += (_, _) => details.Visible = !details.Visible;
            texts.Controls.Add(toggle);
            texts.Controls.Add(details);
        }

        private void Choose(DialogResult button, int command)
        {
            Button = button;
            Command = command;
            Close();
        }

        private void ApplyTheme()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            if (!themeManager.ActiveAndExtended) return;
            // The labels and panels take the colors of the window.
            BackColor = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
            ForeColor = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
        }

        private Icon Picture() => _prompt.Icon switch
        {
            MessageBoxIcon.Error => SystemIcons.Error,
            MessageBoxIcon.Warning => SystemIcons.Warning,
            MessageBoxIcon.Question => SystemIcons.Question,
            MessageBoxIcon.Information => SystemIcons.Information,
            _ => null
        };

        private SystemSound Sound() => _prompt.Icon switch
        {
            MessageBoxIcon.Error => SystemSounds.Hand,
            MessageBoxIcon.Warning => SystemSounds.Exclamation,
            MessageBoxIcon.Question => SystemSounds.Question,
            MessageBoxIcon.Information => SystemSounds.Asterisk,
            _ => null
        };
    }
}
