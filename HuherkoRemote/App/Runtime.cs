using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential;
using HuherkoRemote.Credential.Repositories;
using HuherkoRemote.Messages;
using HuherkoRemote.Plugins;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Dialogs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Threading;
using System.Windows.Forms;
using System.Linq;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;

namespace HuherkoRemote.App
{
    [SupportedOSPlatform("windows")]
    public static class Runtime
    {
        public static bool IsPortableEdition
        {
            get
            {
#if PORTABLE
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Feature flag to enable the credential manager feature
        /// </summary>
        public static bool UseCredentialManager => false;

        public static WindowList WindowList { get; set; } = null!; // initialized during FrmMain startup
        public static MessageCollector MessageCollector { get; } = new MessageCollector();
        public static NotificationAreaIcon NotificationAreaIcon { get; set; } = null!; // initialized on demand by settings/UI
        public static ExternalToolsService ExternalToolsService { get; } = new ExternalToolsService();
        public static PluginService PluginService { get; } = new PluginService();

        public static SecureString EncryptionKey { get; set; } = new RootNodeInfo(RootNodeType.Connection).PasswordString.ConvertToSecureString();

        public static ICredentialRepositoryList CredentialProviderCatalog { get; } = new CredentialRepositoryList();

        public static ConnectionInitiator ConnectionInitiator { get; set; } = new ConnectionInitiator();

        public static ConnectionsService ConnectionsService { get; } = new ConnectionsService(PuttySessionsManager.Instance);
        public static SqliteUserProfileStore UserProfileStore { get; private set; }
        public static UserProfileSession UserProfileSession { get; private set; }

        /// <summary>
        /// Dev-only options repository manager. Only initialized in DEBUG builds.
        /// </summary>
        public static OptionsRepositoryManager OptionsRepositoryManager { get; set; } = new();

        /// <summary>
        /// Set by the /noreconnect (/norc) command line switch: the previously opened sessions are not
        /// reopened at this start. It is not saved, so the switch only applies to the run it was given to.
        /// </summary>
        public static bool NoReconnectToPreviousSessions { get; set; }

        #region Connections Loading/Saving

        public static bool TryInitializeUserProfile()
        {
            string profilesPath = SettingsFileInfo.SettingsPath;
            string databasePath = Path.Combine(profilesPath, SqliteUserProfileStore.DatabaseFileName);
            Properties.OptionsDBsPage settings = Properties.OptionsDBsPage.Default;
            bool profileStoreExists = File.Exists(databasePath);
            if (!ShouldUseUserProfiles(settings.UseUserProfiles, profileStoreExists, settings.UserProfilePromptDeclined))
                return false;
            Optional<SecureString> passwordResult = MiscTools.PasswordDialog("Profile password", true);
            if (!passwordResult.Any())
            {
                if (AskToStopProfilePrompt())
                {
                    SetProfilePromptEnabled(settings, false);
                    settings.Save();
                }
                return false;
            }
            SecureString password = passwordResult.First();

            try
            {
                UserProfileStore = new SqliteUserProfileStore(
                    profilesPath,
                    File.Exists(databasePath) ? null : password);
                UserProfile user = UserProfileStore.EnsureFirstRunUsers(Environment.UserName);
                UserProfileSession administratorSession = UserProfileStore.Authenticate("Admin", password);
                if (administratorSession is not null && !user.HasPassword)
                    UserProfileStore.SetInitialUserPassword(administratorSession, user.Id, password);
                UserProfileSession session = UserProfileStore.Authenticate(user.UserName, password);
                if (session is null)
                    return false;

                IReadOnlyList<ConnectionProfile> profiles = UserProfileStore.GetProfiles(session);
                if (profiles.Count == 0)
                {
                    string defaultProfilePath = Path.Combine(profilesPath, "connections.profile.db");
                    profiles = new[] { UserProfileStore.AddProfile(session, "Default", defaultProfilePath) };
                }
                ConnectionProfile profile = ProfileSelectionDialog.Select(profiles);
                if (profile is null)
                    return false;
                UserProfileSession = session;
                ConnectionsService.ProfileDataProvider = UserProfileStore.OpenProfile(
                    session,
                    profile.Id,
                    new CryptoProviderFactoryFromSettings().Build(),
                    password);
                // The password of the profile protects its connections, so it takes the place of a master password here too.
                OptionPasswords.UseMasterPassword(password, MessageCollector);
                return true;
            }
            catch (Exception ex)
            {
                MessageCollector.AddExceptionMessage("Could not initialize user profiles.", ex);
                UserProfileStore?.Dispose();
                UserProfileStore = null;
                return false;
            }
        }

        /// <summary>
        /// User profiles are opt-in. An existing profile store keeps the prompt,
        /// so connections already saved in a profile are not left behind,
        /// until the user chooses to stop being asked.
        /// </summary>
        internal static bool ShouldUseUserProfiles(bool useUserProfiles, bool profileStoreExists, bool promptDeclined)
        {
            return useUserProfiles || (profileStoreExists && !promptDeclined);
        }

        /// <summary>
        /// Whether the profile password prompt will appear at the next startup.
        /// </summary>
        internal static bool IsProfilePromptEnabled(Properties.OptionsDBsPage settings)
        {
            string databasePath = Path.Combine(SettingsFileInfo.SettingsPath, SqliteUserProfileStore.DatabaseFileName);
            return ShouldUseUserProfiles(settings.UseUserProfiles, File.Exists(databasePath), settings.UserProfilePromptDeclined);
        }

        /// <summary>
        /// Turns the profile password prompt on or off. Off keeps the profile store.
        /// </summary>
        internal static void SetProfilePromptEnabled(Properties.OptionsDBsPage settings, bool enabled)
        {
            settings.UseUserProfiles = enabled;
            settings.UserProfilePromptDeclined = !enabled;
        }

        /// <summary>
        /// Asked whenever the profile prompt is cancelled; Yes is the same as
        /// unticking "Ask for a profile password at startup".
        /// </summary>
        private static bool AskToStopProfilePrompt() =>
            MessageBox.Show(Language.ProfilePromptStopAsking, Application.ProductName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        public static void LoadConnectionsAsync()
        {
            Thread t = new(LoadConnectionsBGd);
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        private static void LoadConnectionsBGd()
        {
            LoadConnections();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="withDialog">
        /// Should we show the file selection dialog to allow the user to select
        /// a connection file
        /// </param>
        public static void LoadConnections(bool withDialog = false)
        {
            string connectionFileName = "";

            try
            {
                // disable sql update checking while we are loading updates
                ConnectionsService.RemoteConnectionsSyncronizer?.Disable();

                if (withDialog)
                {
                    OpenFileDialog loadDialog = DialogFactory.BuildLoadConnectionsDialog();
                    if (loadDialog.ShowDialog() != DialogResult.OK)
                        return;

                    connectionFileName = loadDialog.FileName;
                    Properties.OptionsDBsPage.Default.UseSQLServer = false;
                    Properties.OptionsDBsPage.Default.Save();
                }
                else if (!Properties.OptionsDBsPage.Default.UseSQLServer)
                {
                    connectionFileName = ConnectionsService.GetStartupConnectionFileName();
                }

                ConnectionsService.LoadConnections(Properties.OptionsDBsPage.Default.UseSQLServer, false, connectionFileName);

                if (Properties.OptionsDBsPage.Default.UseSQLServer)
                {
                    ConnectionsService.LastSqlUpdate = DateTime.Now.ToUniversalTime();
                    SqlEncryptionPrompt.OfferAfterLoad();
                } 
				else if (ConnectionsService.ProfileDataProvider is null)
                {
                    ConnectionsService.LastFileUpdate =  System.IO.File.GetLastWriteTime(connectionFileName);
                }

                // re-enable sql update checking after updates are loaded
                ConnectionsService.RemoteConnectionsSyncronizer?.Enable();
            }
            catch (Exception ex)
            {
                ProgramRoot.CloseSplash();

                if (ex is MasterPasswordRequiredException)
                {
                    AskWithoutMasterPassword(ex.Message, withDialog);
                    return;
                }

                if (Properties.OptionsDBsPage.Default.UseSQLServer)
                {
                    MessageCollector.AddExceptionMessage(Language.LoadFromSqlFailed, ex);
                    string content = ex is SqlServerOdbcDriverMissingException ? ex.Message : Language.LoadFromSqlFailedContent;
                    TaskAnswer answer = new TaskPrompt(Language.LoadFromSqlFailed)
                    {
                        Content = content,
                        Details = MiscTools.GetExceptionMessageRecursive(ex),
                        Commands = [Language._TryAgain, Language.CommandOpenConnectionFile, string.Format(Language.CommandExitProgram, Application.ProductName)],
                        Icon = MessageBoxIcon.Error
                    }.Show();
                    switch (answer.Command)
                    {
                        case 0:
                            LoadConnections(withDialog);
                            return;
                        case 1:
                            Properties.OptionsDBsPage.Default.UseSQLServer = false;
                            LoadConnections(true);
                            return;
                        default:
                            Application.Exit();
                            return;
                    }
                }

                if (ex is FileNotFoundException && !withDialog)
                {
                    MessageCollector.AddExceptionMessage(
                                                         string.Format(Language.ConnectionsFileCouldNotBeLoadedNew,
                                                                       connectionFileName), ex,
                                                         MessageClass.InformationMsg);

                    string[] commandButtons =
                    {
                        Language.ConfigurationCreateNew,
                        Language.ConfigurationCustomPath,
                        Language.ConfigurationImportFile,
                        Language.Exit
                    };

                    bool answered = false;
                    while (!answered)
                    {
                        try
                        {
                            TaskAnswer answer = new TaskPrompt(Language.ConnectionFileNotFound) { Commands = commandButtons, Icon = MessageBoxIcon.Question }.Show();

                            switch (answer.Command)
                            {
                                case 0:
                                    answered = ConnectionsService.NewConnectionsFile(connectionFileName);
                                    break;
                                case 1:
                                    LoadConnections(true);
                                    answered = true;
                                    break;
                                case 2:
                                    if (!ConnectionsService.NewConnectionsFile(connectionFileName)) break;
                                    Import.ImportFromFile(ConnectionsService.ConnectionTreeModel.RootNodes[0]);
                                    answered = true;
                                    break;
                                case 3:
                                    Application.Exit();
                                    answered = true;
                                    break;
                            }
                        }
                        catch (Exception exc)
                        {
                            MessageCollector.AddExceptionMessage(string.Format(Language.ConnectionsFileCouldNotBeLoadedNew, connectionFileName), exc, MessageClass.InformationMsg);
                        }
                    }

                    return;
                }

                MessageCollector.AddExceptionStackTrace(
                                                        string.Format(Language.ConnectionsFileCouldNotBeLoaded,
                                                                      connectionFileName), ex);
                if (connectionFileName != ConnectionsService.GetStartupConnectionFileName())
                {
                    LoadConnections(withDialog);
                }
                else
                {
                    MessageBox.Show(FrmMain.Default, string.Format(Language.ErrorStartupConnectionFileLoad, Environment.NewLine, Application.ProductName, ConnectionsService.GetStartupConnectionFileName(), MiscTools.GetExceptionMessageRecursive(ex)), @"Could not load startup file.", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Application.Exit();
                }
            }
        }

        /// <summary>The list was not opened and not changed. If there is an open one, it stays.</summary>
        private static void AskWithoutMasterPassword(string reason, bool withDialog)
        {
            MessageCollector.AddMessage(MessageClass.WarningMsg, reason);
            if (ConnectionsService.ConnectionTreeModel != null)
            {
                ConnectionsService.RemoteConnectionsSyncronizer?.Enable();
                return;
            }

            TaskAnswer answer = new TaskPrompt(reason)
            {
                Commands = [Language._TryAgain, Language.CommandOpenConnectionFile, string.Format(Language.CommandExitProgram, Application.ProductName)],
                Icon = MessageBoxIcon.Warning
            }.Show();
            switch (answer.Command)
            {
                case 0:
                    LoadConnections(withDialog);
                    return;
                case 1:
                    LoadConnections(true);
                    return;
                default:
                    Application.Exit();
                    return;
            }
        }

        #endregion
    }
}