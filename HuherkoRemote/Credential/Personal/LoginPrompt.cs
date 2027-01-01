// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.UI.Dialogs;
using HuherkoRemote.UI.Forms;

namespace HuherkoRemote.Credential.Personal
{
    [SupportedOSPlatform("windows")]
    internal sealed class LoginPrompt : ILoginPrompt
    {
        private const int LongestShownText = 300;

        public LoginAnswer Ask(LoginQuestion question)
        {
            using FrmLogin form = new(question);
            return form.ShowDialog() == DialogResult.OK ? form.GetAnswer() : null;
        }

        public DestinationAnswer Confirm(string connection, string destination, string login)
        {
            // The choice that sends nothing comes first, where the focus starts.
            TaskAnswer answer = new TaskPrompt(Language.PersonalLoginNewServerQuestion)
            {
                Content = string.Format(Language.PersonalLoginNewServerDetails, Printable(connection), Printable(destination), Printable(login), Environment.NewLine),
                Commands = [Language.PersonalLoginEnterOther, Language.PersonalLoginSend],
                Icon = MessageBoxIcon.Warning
            }.Show();
            return answer.Command switch
            {
                0 => DestinationAnswer.OtherLogin,
                1 => DestinationAnswer.Send,
                _ => DestinationAnswer.Cancel
            };
        }

        /// <summary>Someone else can have written the name and the server. They must not add lines to a question.</summary>
        internal static string Printable(string text)
        {
            string line = new((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            return line.Length > LongestShownText ? line[..LongestShownText] + "..." : line;
        }
    }
}
