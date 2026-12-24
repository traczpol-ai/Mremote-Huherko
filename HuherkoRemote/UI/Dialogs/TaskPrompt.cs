// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App.Info;

namespace HuherkoRemote.UI.Dialogs
{
    /// <summary>
    /// A message or question in a window of its own, in the colors of the theme. It offers more than
    /// <see cref="MessageBox"/>: a check box, details that can be opened, and commands with texts of their own.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed record TaskPrompt(string Instruction)
    {
        public string Title { get; init; } = GeneralAppInfo.DisplayName;

        /// <summary>The text below the instruction</summary>
        public string Content { get; init; } = "";

        /// <summary>Text that is only shown after a click, and can be copied</summary>
        public string Details { get; init; } = "";

        /// <summary>The text of the check box. Without a text there is none.</summary>
        public string CheckBox { get; init; } = "";

        /// <summary>One wide button for each text. <see cref="Buttons"/> are not shown then.</summary>
        public IReadOnlyList<string> Commands { get; init; } = [];

        public MessageBoxButtons Buttons { get; init; } = MessageBoxButtons.OK;

        /// <summary>Makes No the button that Enter presses.</summary>
        public bool IsNoDefault { get; init; }

        public MessageBoxIcon Icon { get; init; } = MessageBoxIcon.Information;

        /// <param name="owner">The window to show the prompt over, or null for the middle of the screen</param>
        public TaskAnswer Show(IWin32Window owner = null)
        {
            using TaskPromptForm form = new(this);
            if (owner == null)
                form.StartPosition = FormStartPosition.CenterScreen;

            form.ShowDialog(owner);
            return form.GetAnswer();
        }
    }

    /// <param name="Button">The button. Closing the window counts as Cancel, or as No or OK if there is no Cancel.</param>
    /// <param name="Command">The index of the command, or -1 if none was chosen</param>
    /// <param name="IsChecked">Whether the check box was checked</param>
    public sealed record TaskAnswer(DialogResult Button, int Command, bool IsChecked);
}
