// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.UI.Dialogs
{
    /// <summary>
    /// Asks whether the passwords in the database may be encrypted anew, and about the copies of the tables that this leaves.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlEncryptionPrompt
    {
        /// <summary>Shows a window. Replaced by tests.</summary>
        internal static Func<TaskPrompt, IWin32Window, TaskAnswer> Show { get; set; } = (prompt, owner) => prompt.Show(owner);

        /// <summary>After the list was loaded. Whoever wants to keep the earlier encryption is not asked again for this database.</summary>
        public static void OfferAfterLoad()
        {
            if (!Runtime.ConnectionsService.UsingDatabase || Runtime.ConnectionsService.ProfileDataProvider is not null
                || OptionsDBsPage.Default.SQLReadOnly || OptionsDBsPage.Default.SQLEarlierEncryptionKeptFor == CurrentDatabase)
                return;

            try
            {
                using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
                if (!SqlEncryptionUpgrade.IsPossible(connector)) return;
                ProgramRoot.CloseSplash();
                AskToChange(connector, null);
            }
            catch (Exception ex)
            {
                // The list is loaded and can be used as before.
                Runtime.MessageCollector.AddExceptionMessage(Language.SqlEncryptionFailed, ex, logOnly: false);
            }
        }

        /// <summary>For the button in the options.</summary>
        public static void Manage(IWin32Window owner)
        {
            if (!Runtime.ConnectionsService.UsingDatabase || OptionsDBsPage.Default.SQLReadOnly)
            {
                Show(new TaskPrompt(Language.SqlEncryptionNeedsDatabase) { Title = Language.SqlEncryptionTitle }, owner);
                return;
            }

            try
            {
                using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
                if (SqlEncryptionUpgrade.IsPossible(connector))
                    AskToChange(connector, owner);
                else
                    ShowCopies(connector, owner);
            }
            catch (Exception ex)
            {
                ShowFailure(ex, owner);
            }
        }

        private static string CurrentDatabase =>
            $"{OptionsDBsPage.Default.SQLServerType}|{OptionsDBsPage.Default.SQLHost}|{OptionsDBsPage.Default.SQLDatabaseName}".ToLowerInvariant();

        private static void AskToChange(IDatabaseConnector connector, IWin32Window owner)
        {
            // The first one is the one that Enter presses, so it is the one that changes nothing for others.
            TaskAnswer answer = Show(new TaskPrompt(Language.SqlEncryptionQuestion)
            {
                Title = Language.SqlEncryptionTitle,
                Content = Language.SqlEncryptionWarning,
                Commands = [Language.SqlEncryptionKeep, Language.SqlEncryptionChange],
                Icon = MessageBoxIcon.Warning
            }, owner);

            if (answer.Command == 0)
            {
                OptionsDBsPage.Default.SQLEarlierEncryptionKeptFor = CurrentDatabase;
                OptionsDBsPage.Default.Save();
            }

            if (answer.Command != 1) return;

            RootNodeInfo root = Runtime.ConnectionsService.ConnectionTreeModel.RootNodes.OfType<RootNodeInfo>().First(node => node.Type == RootNodeType.Connection);
            using SecureString key = root.PasswordString.ConvertToSecureString();
            IReadOnlyList<string> copies;
            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                copies = SqlEncryptionUpgrade.Run(connector, key);
            }
            catch (Exception ex)
            {
                ShowFailure(ex, owner);
                return;
            }
            finally
            {
                Cursor.Current = previous;
            }

            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"The passwords in the database are encrypted with AES-256-GCM now. Copies of the tables: {string.Join(", ", copies)}", true);
            Show(new TaskPrompt(Language.SqlEncryptionDone)
            {
                Title = Language.SqlEncryptionTitle,
                Content = copies.Count == 0 ? "" : string.Format(Language.SqlEncryptionCopies, string.Join(", ", copies))
            }, owner);
        }

        private static void ShowCopies(IDatabaseConnector connector, IWin32Window owner)
        {
            IReadOnlyList<string> copies = SqlEncryptionBackup.Find(connector);
            TaskPrompt prompt = new(Language.SqlEncryptionIsCurrent) { Title = Language.SqlEncryptionTitle };
            if (copies.Count == 0)
            {
                Show(prompt, owner);
                return;
            }

            string names = string.Join(", ", copies);
            TaskAnswer answer = Show(prompt with
            {
                Content = string.Format(Language.SqlEncryptionCopies, names), Commands = [Language.SqlEncryptionKeepCopies, Language.SqlEncryptionDeleteCopies]
            }, owner);
            if (answer.Command != 1) return;

            TaskAnswer confirmation = Show(new TaskPrompt(Language.SqlEncryptionDeleteCopiesQuestion)
            {
                Title = Language.SqlEncryptionTitle, Content = names, Buttons = MessageBoxButtons.YesNo, IsNoDefault = true, Icon = MessageBoxIcon.Warning
            }, owner);
            if (confirmation.Button == DialogResult.Yes) SqlEncryptionBackup.Delete(connector, copies);
        }

        private static void ShowFailure(Exception ex, IWin32Window owner)
        {
            Runtime.MessageCollector.AddExceptionMessage(Language.SqlEncryptionFailed, ex);
            Show(new TaskPrompt(Language.SqlEncryptionFailed)
            {
                Title = Language.SqlEncryptionTitle, Content = ex.Message, Details = MiscTools.GetExceptionMessageRecursive(ex), Icon = MessageBoxIcon.Error
            }, owner);
        }
    }
}
