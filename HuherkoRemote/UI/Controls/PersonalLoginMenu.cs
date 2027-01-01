// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.Versioning;
using System.Security;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Dialogs;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>The items of the context menu of the tree for lists in which every user has logins of their own.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class PersonalLoginMenu
    {
        private readonly Func<ConnectionInfo> _selected;
        private readonly ToolStripMenuItem _edit = new() { Name = "_cMenTreePersonalLoginEdit" };
        private readonly ToolStripMenuItem _editGateway = new() { Name = "_cMenTreePersonalLoginEditGateway" };
        private readonly ToolStripMenuItem _forget = new() { Name = "_cMenTreePersonalLoginForget" };

        public PersonalLoginMenu(Func<ConnectionInfo> selected)
        {
            _selected = selected;
            Login.DropDownItems.AddRange([_edit, _editGateway, _forget]);
            _edit.Click += (_, _) => PersonalLogins.Edit(_selected(), PersonalLoginKind.Server);
            _editGateway.Click += (_, _) => PersonalLogins.Edit(_selected(), PersonalLoginKind.Gateway);
            _forget.Click += (_, _) => PersonalLogins.Forget(_selected());
            Mode.Click += (_, _) => ChangeMode();
        }

        /// <summary>The login of the user for the selected connection or folder</summary>
        public ToolStripMenuItem Login { get; } = new() { Name = "_cMenTreePersonalLogin" };

        /// <summary>The setting of the whole database, below its root</summary>
        public ToolStripMenuItem Mode { get; } = new() { Name = "_cMenTreePersonalLoginMode" };

        public void ApplyLanguage()
        {
            Login.Text = Language.PersonalLogin;
            _edit.Text = Language.PersonalLoginEdit;
            _editGateway.Text = Language.PersonalLoginEditGateway;
            _forget.Text = Language.PersonalLoginForget;
            Mode.Text = Language.LoginMode;
        }

        public void Update(ConnectionInfo node)
        {
            // Not read back from the item: it is not visible before the menu is.
            bool hasPersonalLogins = PersonalLogins.DatabaseOf(node) != null;
            Login.Visible = hasPersonalLogins;
            _forget.Enabled = hasPersonalLogins && PersonalLogins.IsRememberedFor(node);
            Mode.Visible = Runtime.ConnectionsService.UsingDatabase && node is RootNodeInfo { Type: RootNodeType.Connection };
            Mode.Enabled = !OptionsDBsPage.Default.SQLReadOnly;
        }

        private void ChangeMode()
        {
            if (_selected() is not RootNodeInfo root) return;

            bool turnOn = root.PersonalLoginsDatabaseId == null;
            bool deletePasswords = false;
            if (turnOn)
            {
                // Closing the window changes nothing. Nothing is deleted without choosing it twice.
                int choice = new TaskPrompt(Language.LoginModePersonalQuestion)
                {
                    Title = Language.LoginMode,
                    Content = Language.LoginModePersonalDetails,
                    Commands = [Language.LoginModePersonalKeep, Language.LoginModePersonalDelete, Language.LoginModeNoChange],
                    Icon = MessageBoxIcon.Question
                }.Show().Command;
                if (choice is not (0 or 1)) return;
                deletePasswords = choice == 1;
                if (deletePasswords && !Confirm(Language.LoginModeDeleteQuestion, Language.LoginModeDeleteDetails)) return;
            }
            else if (!Confirm(Language.LoginModeSharedQuestion, Language.LoginModeSharedDetails))
            {
                return;
            }

            string backup = null;
            try
            {
                // The list is loaded again afterwards, which would drop changes that are not saved yet.
                ConnectionsService service = Runtime.ConnectionsService;
                if (!service.SaveConnections(service.ConnectionTreeModel, true, new SaveFilter(), service.ConnectionFileName)) return;

                using (IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings())
                {
                    connector.Connect();
                    using SecureString key = MasterPasswordGate.RootOf(service.ConnectionTreeModel).PasswordString.ConvertToSecureString();
                    if (turnOn) backup = SqlPersonalLogins.TurnOn(connector, deletePasswords, key);
                    else SqlPersonalLogins.TurnOff(connector, key);
                }

                service.LoadConnections(true, false, "");
            }
            catch (Exception ex)
            {
                new TaskPrompt(Language.LoginModeFailed) { Title = Language.LoginMode, Content = ex.Message, Icon = MessageBoxIcon.Error }.Show();
                Runtime.MessageCollector.AddExceptionStackTrace(Language.LoginModeFailed, ex);
                return;
            }

            if (backup != null)
                new TaskPrompt(Language.LoginModeDeleted) { Title = Language.LoginMode, Content = string.Format(Language.LoginModeDeletedDetails, backup) }.Show();
        }

        private static bool Confirm(string question, string details) => new TaskPrompt(question)
        {
            Title = Language.LoginMode, Content = details, Buttons = MessageBoxButtons.YesNo, IsNoDefault = true, Icon = MessageBoxIcon.Warning
        }.Show().Button == DialogResult.Yes;
    }
}
