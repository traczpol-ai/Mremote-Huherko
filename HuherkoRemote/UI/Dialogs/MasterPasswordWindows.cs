// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Windows.Forms;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Forms;

namespace HuherkoRemote.UI.Dialogs
{
    [SupportedOSPlatform("windows")]
    internal sealed class MasterPasswordWindows : IMasterPasswordWindows
    {
        public SecureString AskExisting(ConnectionListIdentity list) => MiscTools.PasswordDialog(list.Name, false).FirstOrDefault();

        public SecureString AskDatabaseLogin(ConnectionListIdentity list, string user) =>
            MiscTools.PasswordDialog(string.Format(Language.DatabaseLoginOf, user, list.Name), false).FirstOrDefault();

        public SecureString AskNew(ConnectionListIdentity list, bool isNewList)
        {
            TaskPrompt prompt = new(Language.MasterPasswordNeeded)
            {
                Title = Language.MasterPassword,
                Content = isNewList ? Language.MasterPasswordNeededNew : string.Format(list.IsDatabase ? Language.MasterPasswordNeededDatabase : Language.MasterPasswordNeededFile, list.Name),
                Commands = [Language.MasterPasswordSet, isNewList ? Language._Cancel : Language.MasterPasswordNotNow],
                Icon = MessageBoxIcon.Information
            };
            return Ask(list, prompt);
        }

        public SecureString AskChanged(ConnectionListIdentity list) =>
            Ask(list, new TaskPrompt(Language.MasterPasswordOnlyChange) { Title = Language.MasterPassword, Commands = [Language.MasterPasswordChange, Language._Cancel], Icon = MessageBoxIcon.Information });

        public void RefuseDefault() => new TaskPrompt(Language.MasterPasswordIsDefault) { Title = Language.MasterPassword, Icon = MessageBoxIcon.Warning }.Show(Owner);

        public HelloAnswer OfferHello() => new TaskPrompt(Language.WindowsHelloOffer)
        {
            Title = Language.MasterPassword,
            Content = Language.WindowsHelloOfferContent,
            Commands = [Language.WindowsHelloOfferYes, Language.WindowsHelloOfferNever],
            Icon = MessageBoxIcon.Question
        }.Show(Owner).Command switch
        {
            0 => HelloAnswer.Yes,
            1 => HelloAnswer.Never,
            _ => HelloAnswer.Later
        };

        public void ShowHelloFailed() => new TaskPrompt(Language.WindowsHelloFailed) { Title = Language.MasterPassword, Icon = MessageBoxIcon.Warning }.Show(Owner);

        public void WarnReadOnly(ConnectionListIdentity list) => new TaskPrompt(string.Format(Language.MasterPasswordReadOnly, list.Name))
        {
            Title = Language.MasterPassword, Content = Language.MasterPasswordReadOnlyContent, Icon = MessageBoxIcon.Warning
        }.Show(Owner);

        public void ShowNotSaved(ConnectionListIdentity list, Exception error) => new TaskPrompt(string.Format(Language.MasterPasswordNotSaved, list.Name))
        {
            Title = Language.MasterPassword, Content = Language.MasterPasswordNotSavedContent, Details = MiscTools.GetExceptionMessageRecursive(error), Icon = MessageBoxIcon.Error
        }.Show(Owner);

        public bool ShowProtected(ConnectionListIdentity list, string copy)
        {
            TaskPrompt prompt = new(string.Format(Language.MasterPasswordDone, list.Name)) { Title = Language.MasterPassword };
            if (list.IsDatabase)
            {
                (prompt with { Content = string.Format(Language.MasterPasswordDoneDatabase, copy) }).Show(Owner);
                return false;
            }

            return (prompt with
            {
                Content = string.Format(Language.MasterPasswordDoneFile, copy), Commands = [Language.MasterPasswordKeepCopy, Language.MasterPasswordDeleteCopy]
            }).Show(Owner).Command == 1;
        }

        private static IWin32Window Owner => FrmMain.IsCreated && FrmMain.Default.Visible && !FrmMain.Default.InvokeRequired ? FrmMain.Default : null;

        /// <summary>The question again when the password window is cancelled, so that nobody ends up without an explanation.</summary>
        private static SecureString Ask(ConnectionListIdentity list, TaskPrompt prompt)
        {
            while (prompt.Show(Owner).Command == 0)
                if (MiscTools.PasswordDialog(list.Name, true).FirstOrDefault() is { Length: > 0 } password) return password;
            return null;
        }
    }
}
