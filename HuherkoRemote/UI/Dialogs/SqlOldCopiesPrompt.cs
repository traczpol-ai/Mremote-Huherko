// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;

namespace HuherkoRemote.UI.Dialogs
{
    /// <summary>Shows the copies with old passwords in the database, and deletes one if the user wants that and confirms it.</summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlOldCopiesPrompt
    {
        /// <summary>More buttons would not fit on a small screen. The others follow when these are deleted.</summary>
        private const int MaxCopies = 6;

        /// <summary>Shows a window. Replaced by tests.</summary>
        internal static Func<TaskPrompt, IWin32Window, TaskAnswer> Show { get; set; } = (prompt, owner) => prompt.Show(owner);

        /// <summary>The database whose list is open and may be changed, or null.</summary>
        public static string CurrentDatabase =>
            Runtime.ConnectionsService is { UsingDatabase: true, ProfileDataProvider: null, ConnectionTreeModel: not null } && !OptionsDBsPage.Default.SQLReadOnly
                ? $"{OptionsDBsPage.Default.SQLServerType}|{OptionsDBsPage.Default.SQLHost}|{OptionsDBsPage.Default.SQLDatabaseName}".ToLowerInvariant()
                : null;

        /// <summary>The oldest copy of which the user should be reminded now, or null. Shows nothing.</summary>
        public static SqlOldCopy FindDue(string database, DateTime now)
        {
            using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
            return SqlOldCopies.Find(connector).FirstOrDefault(copy => SqlOldCopyReminders.IsDue(OptionsDBsPage.Default.SQLOldCopyReminders, database, copy, now)
                && SqlOldCopies.IsReplaced(connector, copy) && SqlOldCopies.CanDelete(connector, copy));
        }

        /// <summary>The reminder of one copy.</summary>
        public static void Remind(string database, SqlOldCopy copy, DateTime now, IWin32Window owner)
        {
            // The first one is the one that Enter presses, so it changes nothing. Closing the window counts like it.
            TaskAnswer answer = Show(new TaskPrompt(Language.SqlOldCopiesReminder)
            {
                Title = Language.SqlOldCopiesTitle,
                Content = Describe(copy, true) + Paragraph + Language.SqlOldCopiesLimits,
                Commands = [Language.SqlOldCopiesLater, Language.SqlOldCopiesDelete, Language.SqlOldCopiesNever]
            }, owner);

            if (answer.Command == 1 && Delete(copy, true, owner)) return;
            using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
            OptionsDBsPage.Default.SQLOldCopyReminders = SqlOldCopyReminders.Answer(OptionsDBsPage.Default.SQLOldCopyReminders, database, copy,
                answer.Command == 2 ? null : now + SqlOldCopyReminders.AgainAfter, SqlOldCopies.Find(connector));
            OptionsDBsPage.Default.Save();
        }

        /// <summary>For the button in the options: all copies, also those the user does not want to be reminded of.</summary>
        public static void Manage(IWin32Window owner)
        {
            try
            {
                if (CurrentDatabase == null)
                {
                    Show(new TaskPrompt(Language.SqlEncryptionNeedsDatabase) { Title = Language.SqlOldCopiesTitle }, owner);
                    return;
                }

                while (true)
                {
                    (IReadOnlyList<SqlOldCopy> copies, bool[] isReplaced) = Read();
                    if (copies.Count == 0)
                    {
                        Show(new TaskPrompt(Language.SqlOldCopiesNone) { Title = Language.SqlOldCopiesTitle }, owner);
                        return;
                    }

                    SqlOldCopy[] shown = copies.Take(MaxCopies).ToArray();
                    int choice = Show(new TaskPrompt(Language.SqlOldCopiesChoose)
                    {
                        Title = Language.SqlOldCopiesTitle,
                        Content = Language.SqlOldCopiesLimits,
                        Commands = [Language.SqlOldCopiesKeep, .. shown.Select(copy => string.Format(copy.Kind == SqlOldCopyKind.SharedPasswords ? Language.SqlOldCopiesDeleteShared : Language.SqlOldCopiesDeleteEncryption, Time(copy)))]
                    }, owner).Command - 1;
                    if (choice < 0 || !Delete(shown[choice], isReplaced[choice], owner) || copies.Count == 1) return;
                }
            }
            catch (Exception ex)
            {
                ShowFailure(Language.SqlOldCopiesFailed, ex, owner);
            }
        }

        private static (IReadOnlyList<SqlOldCopy>, bool[]) Read()
        {
            using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
            IReadOnlyList<SqlOldCopy> copies = SqlOldCopies.Find(connector);
            return (copies, copies.Select(copy => SqlOldCopies.IsReplaced(connector, copy)).ToArray());
        }

        /// <returns>Whether the copy is gone</returns>
        private static bool Delete(SqlOldCopy copy, bool isReplaced, IWin32Window owner)
        {
            TaskAnswer confirmation = Show(new TaskPrompt(Language.SqlOldCopiesConfirm)
            {
                Title = Language.SqlOldCopiesTitle, Content = Describe(copy, isReplaced) + Paragraph + Language.SqlOldCopiesConfirmDetails,
                Buttons = MessageBoxButtons.YesNo, IsNoDefault = true, Icon = MessageBoxIcon.Warning
            }, owner);
            if (confirmation.Button != DialogResult.Yes) return false;

            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
                SqlOldCopies.Delete(connector, copy);
            }
            catch (Exception ex)
            {
                ShowFailure(Language.SqlOldCopiesNotDeleted, ex, owner);
                return false;
            }
            finally
            {
                Cursor.Current = previous;
            }

            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Deleted from the database: {string.Join(", ", copy.Tables)}", true);
            Show(new TaskPrompt(Language.SqlOldCopiesDeleted) { Title = Language.SqlOldCopiesTitle, Content = Language.SqlOldCopiesDeletedDetails }, owner);
            return true;
        }

        private static string Paragraph => Environment.NewLine + Environment.NewLine;

        private static string Describe(SqlOldCopy copy, bool isReplaced) =>
            string.Format(copy.Kind == SqlOldCopyKind.SharedPasswords ? Language.SqlOldCopiesShared : Language.SqlOldCopiesEncryption, Time(copy), string.Join(", ", copy.Tables))
            + Paragraph + (isReplaced ? Language.SqlOldCopiesReplaced : Language.SqlOldCopiesNotReplaced);

        private static string Time(SqlOldCopy copy) => copy.Created.ToLocalTime().ToString("g");

        private static void ShowFailure(string instruction, Exception ex, IWin32Window owner)
        {
            Runtime.MessageCollector.AddExceptionMessage(instruction, ex);
            Show(new TaskPrompt(instruction)
            {
                Title = Language.SqlOldCopiesTitle, Content = ex.Message, Details = MiscTools.GetExceptionMessageRecursive(ex), Icon = MessageBoxIcon.Error
            }, owner);
        }
    }
}
