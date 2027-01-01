using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Connections.Multiuser;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Properties;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security.Factories;

namespace HuherkoRemote.Connection
{
    [SupportedOSPlatform("windows")]
    public class ConnectionsService
    {
        private static readonly object SaveLock = new();
        private readonly PuttySessionsManager _puttySessionsManager;
        private readonly IDataProvider<string> _localConnectionPropertiesDataProvider = new FileDataProvider(Path.Combine(SettingsFileInfo.SettingsPath, SettingsFileInfo.LocalConnectionProperties));
        private readonly LocalConnectionPropertiesXmlSerializer _localConnectionPropertiesSerializer = new LocalConnectionPropertiesXmlSerializer();
        private bool _batchingSaves = false;
        private bool _saveRequested = false;
        private bool _saveAsyncRequested = false;
        private ConnectionsSaveReason _requestedReasons = ConnectionsSaveReason.None;

        // What another program has saved in the open file, as long as the user's version is not saved.
        private ConnectionsFileVersion _otherVersion;
        private bool _isReloading;

        public ConnectionsService(PuttySessionsManager puttySessionsManager)
        {
            _puttySessionsManager = puttySessionsManager ?? throw new ArgumentNullException(nameof(puttySessionsManager));
            UnsavedChanges = new UnsavedConnectionChanges(this);
        }

        internal UnsavedConnectionChanges UnsavedChanges { get; }

        /// <summary>Whether the open list could not be saved, because another program has changed its file.</summary>
        internal bool HasFileConflict => _otherVersion != null;

        public bool IsConnectionsFileLoaded { get; set; }
        public bool UsingDatabase { get; private set; }
        public string ConnectionFileName { get; private set; }
        public IConnectionProfileDataProvider ProfileDataProvider { get; set; }
        public RemoteConnectionsSyncronizer RemoteConnectionsSyncronizer { get; set; }
        public DateTime LastSqlUpdate { get; set; }
		public DateTime LastFileUpdate { get; set; }

        public ConnectionTreeModel ConnectionTreeModel { get; private set; }

        /// <summary>
        /// Requires a master password for every list. The application sets it before it loads the first one. Without it, as in tests
        /// of other things, nobody is asked.
        /// </summary>
        internal MasterPasswordGate MasterPassword { get; set; }

        // Of the file that is just being made, so that it is not asked for a second time.
        private SecureString _newMasterPassword;

        /// <summary>The list that is open.</summary>
        internal ConnectionListIdentity CurrentList => UsingDatabase ? ConnectionListIdentity.ForDatabase() : ConnectionListIdentity.ForFile(ConnectionFileName);

        /// <returns>False if there is no new file, for example because the user did not set a master password.</returns>
        public bool NewConnectionsFile(string filename)
        {
            try
            {
                filename.ThrowIfNullOrEmpty(nameof(filename));
                ConnectionTreeModel newConnectionsModel = new();
                RootNodeInfo root = new(RootNodeType.Connection);
                if (MasterPassword != null && ProfileDataProvider is null && !MasterPassword.SetForNewList(root, ConnectionListIdentity.ForFile(filename)))
                    return false;
                newConnectionsModel.AddRootNode(root);
                SaveConnections(newConnectionsModel, false, new SaveFilter(), filename, true);
                _newMasterPassword = MasterPasswordGate.HasPassword(root) ? root.PasswordString.ConvertToSecureString() : null;
                LoadConnections(false, false, filename);
                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.CouldNotCreateNewConnectionsFile, ex);
                return false;
            }
            finally
            {
                _newMasterPassword = null;
            }
        }

        public ConnectionInfo CreateQuickConnect(string connectionString, ProtocolType protocol)
        {
            try
            {
                QuickConnectAddress address = QuickConnectAddress.Parse(connectionString);

                ConnectionInfo newConnectionInfo = new();
                newConnectionInfo.CopyFrom(DefaultConnectionInfo.Instance);

                newConnectionInfo.Name = Properties.OptionsTabsPanelsPage.Default.IdentifyQuickConnectTabs
                    ? string.Format(Language.Quick, address.Host)
                    : address.Host;

                newConnectionInfo.Protocol = protocol;
                newConnectionInfo.Hostname = address.Host;
                newConnectionInfo.Username = address.Username;

                if (address.Port is int port)
                    newConnectionInfo.Port = port;
                else
                    newConnectionInfo.SetDefaultPort();

                if (string.IsNullOrEmpty(newConnectionInfo.Panel))
                    newConnectionInfo.Panel = Language.General;

                newConnectionInfo.IsQuickConnect = true;

                return newConnectionInfo;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.QuickConnectFailed, ex, logOnly: false);
                return null;
            }
        }

        /// <summary>
        /// Load connections from a source. <see cref="connectionFileName"/> is ignored if
        /// <see cref="useDatabase"/> is true.
        /// </summary>
        /// <param name="useDatabase"></param>
        /// <param name="import"></param>
        /// <param name="connectionFileName"></param>
        public void LoadConnections(bool useDatabase, bool import, string connectionFileName)
        {
            ConnectionTreeModel oldConnectionTreeModel = ConnectionTreeModel;
            bool oldIsUsingDatabaseValue = UsingDatabase;

            // Whoever opened a profile has typed its password already.
            MasterPasswordGate masterPassword = ProfileDataProvider is null ? MasterPassword : null;
            ConnectionListIdentity list = masterPassword == null ? null : useDatabase ? ConnectionListIdentity.ForDatabase() : ConnectionListIdentity.ForFile(connectionFileName);
            SecureString typed = useDatabase ? masterPassword?.UnlockDatabaseLogin(list) : null;
            MasterPasswordRequest request = masterPassword?.Request(list, KnownMasterPassword(useDatabase) ?? typed);

            IConnectionsLoader connectionLoader;
            if (ProfileDataProvider is not null)
                connectionLoader = new ProfileConnectionsLoader(ProfileDataProvider);
            else if (useDatabase)
                connectionLoader = request == null
                    ? new SqlConnectionsLoader(_localConnectionPropertiesSerializer, _localConnectionPropertiesDataProvider)
                    : new SqlConnectionsLoader(_localConnectionPropertiesSerializer, _localConnectionPropertiesDataProvider) { AuthenticationRequestor = request.Ask };
            else
                connectionLoader = new XmlConnectionsLoader(connectionFileName) { AuthenticationRequestor = request == null ? null : request.Ask };

            bool wasLoaded = IsConnectionsFileLoaded;
            ConnectionTreeModel newConnectionTreeModel;
            string copyWithoutMasterPassword = null;
            try
            {
                newConnectionTreeModel = connectionLoader.Load();
                if (newConnectionTreeModel != null && masterPassword != null)
                {
                    request.Complete();
                    copyWithoutMasterPassword = masterPassword.Protect(newConnectionTreeModel, list, StorageOf(useDatabase, connectionFileName));
                }
            }
            catch
            {
                // The tree that is open stays open, so edits to it have to keep being saved. Only the
                // file that has just turned out to be unreadable must not be overwritten.
                bool isTheOpenFile = !useDatabase && !UsingDatabase && ProfileDataProvider is null &&
                                     string.Equals(connectionFileName, ConnectionFileName, StringComparison.OrdinalIgnoreCase);
                IsConnectionsFileLoaded = wasLoaded && !isTheOpenFile;
                throw;
            }

            if (useDatabase)
                LastSqlUpdate = DateTime.Now.ToUniversalTime();

            if (newConnectionTreeModel == null)
            {
                DialogFactory.ShowLoadConnectionsFailedDialog(connectionFileName, "Decrypting connection file failed", IsConnectionsFileLoaded);
                return;
            }

            IsConnectionsFileLoaded = true;
            ConnectionFileName = connectionFileName;
            Properties.OptionsConnectionsPage.Default.ConnectionFilePath = connectionFileName;

            UsingDatabase = useDatabase;

            if (!import)
            {
                _puttySessionsManager.AddSessions();
                if (OptionsAdvancedPage.Default.ShowPuttySessionsInTree)
                    newConnectionTreeModel.RootNodes.AddRange(_puttySessionsManager.RootPuttySessionsNodes);
            }

            ConnectionTreeModel = newConnectionTreeModel;
            _otherVersion = null;
            UpdateCustomConsPathSetting(connectionFileName);
            RaiseConnectionsLoadedEvent(oldConnectionTreeModel, newConnectionTreeModel, oldIsUsingDatabaseValue, useDatabase, connectionFileName);
            Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, $"Connections loaded using {connectionLoader.GetType().Name}");

            if (masterPassword == null) return;
            RootNodeInfo root = MasterPasswordGate.RootOf(newConnectionTreeModel);
            if (MasterPasswordGate.HasPassword(root))
            {
                using SecureString password = root.PasswordString.ConvertToSecureString();
                OptionPasswords.UseMasterPassword(password, Runtime.MessageCollector);
            }

            if (copyWithoutMasterPassword != null) masterPassword.ShowProtected(list, copyWithoutMasterPassword);
            if (request.WasTyped || copyWithoutMasterPassword != null || _newMasterPassword != null)
            {
                using SecureString password = MasterPasswordGate.RootOf(newConnectionTreeModel).PasswordString.ConvertToSecureString();
                masterPassword.OfferHello(list, password);
            }
        }

        /// <summary>A shared list is loaded again after each change of another user, which must not ask every time.</summary>
        private SecureString KnownMasterPassword(bool useDatabase)
        {
            if (_newMasterPassword != null) return _newMasterPassword;
            if (ConnectionTreeModel == null || (!_isReloading && (!useDatabase || !UsingDatabase))) return null;
            RootNodeInfo root = MasterPasswordGate.RootOf(ConnectionTreeModel);
            return MasterPasswordGate.HasPassword(root) ? root.PasswordString.ConvertToSecureString() : null;
        }

        private IConnectionListStorage StorageOf(bool useDatabase, string connectionFileName) => useDatabase
            ? new DatabaseStorage(new SqlConnectionsSaver(new SaveFilter(), _localConnectionPropertiesSerializer, _localConnectionPropertiesDataProvider)
            {
                ExpectedKey = new RootNodeInfo(RootNodeType.Connection).DefaultPassword.ConvertToSecureString()
            }, SettingsFileInfo.SettingsPath)
            : new ConnectionsFileStorage(connectionFileName);

        /// <summary>
        /// When turned on, calls to <see cref="SaveConnections()"/> or
        /// <see cref="SaveConnectionsAsync"/> will not immediately execute.
        /// Instead, they will be deferred until <see cref="EndBatchingSaves"/>
        /// is called.
        /// </summary>
        public void BeginBatchingSaves()
        {
            _batchingSaves = true;
        }

        /// <summary>
        /// Immediately executes a single <see cref="SaveConnections()"/> or
        /// <see cref="SaveConnectionsAsync"/> if one has been requested
        /// since calling <see cref="BeginBatchingSaves"/>.
        /// </summary>
        public void EndBatchingSaves()
        {
            _batchingSaves = false;

            // Taken back, or every later batch would save without a request.
            bool saveAsyncRequested = _saveAsyncRequested;
            bool saveRequested = _saveRequested;
            _saveAsyncRequested = false;
            ConnectionsSaveReason reasons = _requestedReasons;
            _saveRequested = false;
            _requestedReasons = ConnectionsSaveReason.None;

            if (saveAsyncRequested)
                SaveConnectionsAsync(reason: reasons);
            else if (saveRequested)
                SaveConnections(reasons);
        }

		/// <summary>
		/// All calls to <see cref="SaveConnections()"/> or <see cref="SaveConnectionsAsync"/>
		/// will be deferred until the returned <see cref="DisposableAction"/> is disposed.
		/// Once disposed, this will immediately executes a single <see cref="SaveConnections()"/>
		/// or <see cref="SaveConnectionsAsync"/> if one has been requested.
		/// Place this call in a 'using' block to represent a batched saving context.
		/// </summary>
		/// <returns></returns>
		public DisposableAction BatchedSavingContext()
        {
			return new DisposableAction(BeginBatchingSaves, EndBatchingSaves);
        }

        /// <summary>
        /// Saves the currently loaded <see cref="ConnectionTreeModel"/> with
        /// no <see cref="SaveFilter"/>.
        /// </summary>
        /// <returns>True when the connections were written.</returns>
        public bool SaveConnections()
        {
            return SaveConnections(ConnectionsSaveReason.Save);
        }

        /// <summary>
        /// Saves the currently loaded <see cref="ConnectionTreeModel"/> with
        /// no <see cref="SaveFilter"/>.
        /// </summary>
        /// <param name="reason">Decides, with the options, whether a backup of the file is made first.</param>
        /// <returns>True when the connections were written.</returns>
        public bool SaveConnections(ConnectionsSaveReason reason)
        {
            return SaveConnections(ConnectionTreeModel, UsingDatabase, new SaveFilter(), ConnectionFileName, reason: reason);
        }

        /// <summary>
        /// Saves the given <see cref="ConnectionTreeModel"/>.
        /// If <see cref="useDatabase"/> is true, <see cref="connectionFileName"/> is ignored
        /// </summary>
        /// <param name="connectionTreeModel"></param>
        /// <param name="useDatabase"></param>
        /// <param name="saveFilter"></param>
        /// <param name="connectionFileName"></param>
        /// <param name="forceSave">Bypasses safety checks that prevent saving if a connection file isn't loaded.</param>
        /// <param name="propertyNameTrigger">
        /// Optional. The name of the property that triggered
        /// this save.
        /// </param>
        /// <param name="reason">Decides, with the options, whether a backup of the file is made first.</param>
        /// <returns>True when the connections were written.</returns>
        public bool SaveConnections(ConnectionTreeModel connectionTreeModel, bool useDatabase, SaveFilter saveFilter, string connectionFileName, bool forceSave = false, string propertyNameTrigger = "", ConnectionsSaveReason reason = ConnectionsSaveReason.Save)
        {
            if (connectionTreeModel == null)
                return false;

            if (!forceSave && !IsConnectionsFileLoaded)
                return false;

            // Never under the default key, which is public.
            if (MasterPassword != null && ProfileDataProvider is null && !MasterPassword.IsProtected(connectionTreeModel, useDatabase))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.WarningNotSavedWithoutMasterPassword);
                return false;
            }

            if (_batchingSaves)
            {
                _saveRequested = true;
                _requestedReasons |= reason;
                return false;
            }

            try
            {
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, "Saving connections...");
                RemoteConnectionsSyncronizer?.Disable();

                bool previouslyUsingDatabase = UsingDatabase;

                ISaver<ConnectionTreeModel> saver;
                if (ProfileDataProvider is not null)
                    saver = new ProfileConnectionsSaver(ProfileDataProvider, saveFilter);
                else if (useDatabase)
                    saver = new SqlConnectionsSaver(saveFilter, _localConnectionPropertiesSerializer, _localConnectionPropertiesDataProvider);
                else
                    saver = new XmlConnectionsSaver(connectionFileName, saveFilter, reason) { IsOpenFile = true };

                saver.Save(connectionTreeModel, propertyNameTrigger);

                if (UsingDatabase)
                    LastSqlUpdate = DateTime.Now.ToUniversalTime();

                // In a file, the logins are saved with the connections again. The passwords of the user do not get there.
                if (!useDatabase && ProfileDataProvider is null)
                    foreach (RootNodeInfo root in connectionTreeModel.RootNodes.OfType<RootNodeInfo>())
                        root.PersonalLoginsDatabaseId = null;

                UsingDatabase = useDatabase;
                ConnectionFileName = connectionFileName;
                _otherVersion = null;
                RaiseConnectionsSavedEvent(connectionTreeModel, previouslyUsingDatabase, UsingDatabase, connectionFileName);
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, "Successfully saved connections");
                return true;
            }
            catch (ConnectionsFileChangedException ex)
            {
                OnFileChangedByAnother(ex.Current, connectionFileName, reason);
                return false;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage(string.Format(Language.ConnectionsFileCouldNotSaveAs, connectionFileName), ex, logOnly: false);
                return false;
            }
            finally
            {
                RemoteConnectionsSyncronizer?.Enable();
            }
        }

        // Every edit and every tick of the timer gets here until the user has decided, so they are not asked each time.
        private void OnFileChangedByAnother(ConnectionsFileVersion current, string fileName, ConnectionsSaveReason reason)
        {
            bool isNew = _otherVersion?.HasSameBytes(current) != true;
            _otherVersion = current;
            if (isNew) Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.ConnectionsFileConflict, fileName));

            // At exit nobody is asked; KeepOwnVersionAtExit comes next.
            if (reason.HasFlag(ConnectionsSaveReason.Exit)) return;
            // Without changes of the user there is nothing to decide yet.
            if (reason == ConnectionsSaveReason.Save || (isNew && UnsavedChanges.ExistInConnections))
                FileConflict?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Does what the user decided about the file that another program has changed. Whatever they choose, a version is only
        /// dropped if they said so.
        /// </summary>
        internal void ResolveFileConflict(ConnectionsFileConflictAnswer answer)
        {
            if (answer == ConnectionsFileConflictAnswer.Later || !HasFileConflict || ConnectionTreeModel == null || UsingDatabase || ProfileDataProvider is not null)
                return;

            if (answer == ConnectionsFileConflictAnswer.Overwrite)
            {
                // Read again: it can have changed once more while the question was open.
                if (ConnectionsFileVersion.Read(ConnectionFileName) is { } other)
                {
                    ConnectionsFileConflict.Report(ConnectionsFileConflict.KeepOther(other, ConnectionFileName), false);
                    ConnectionTreeModel.FileVersion = other;
                }

                SaveConnections();
                return;
            }

            if (answer == ConnectionsFileConflictAnswer.KeepCopyAndReload)
                ConnectionsFileConflict.Report(ConnectionsFileConflict.KeepOwn(ConnectionTreeModel, ConnectionFileName), true);

            _isReloading = true;
            try
            {
                LoadConnections(false, false, ConnectionFileName);
            }
            catch
            {
                // The open list stays usable. It cannot overwrite the file, which is still another version.
                IsConnectionsFileLoaded = true;
                throw;
            }
            finally
            {
                _isReloading = false;
            }
        }

        /// <summary>
        /// Saves the user's version as a copy if the program closes before they decided about the file that another program has
        /// changed. They are told at the next start.
        /// </summary>
        internal void KeepOwnVersionAtExit()
        {
            if (!HasFileConflict || ConnectionTreeModel == null || !UnsavedChanges.ExistInConnections) return;
            try
            {
                OwnVersionNotice.Add(ConnectionsFileConflict.KeepOwn(ConnectionTreeModel, ConnectionFileName));
            }
            catch (Exception ex)
            {
                // The rest of the exit does not depend on it.
                Runtime.MessageCollector.AddExceptionMessage(Language.ConnectionsFileConflictFailed, ex, logOnly: false);
            }
        }

        /// <summary>
        /// Saves the open connections to another file. That file is the open one from then on, also
        /// after the next start. Nothing changes when it cannot be written.
        /// </summary>
        /// <returns>True when the connections were written.</returns>
        public bool SaveConnectionsAs(string newFileName)
        {
            if (!SaveConnections(ConnectionTreeModel, false, new SaveFilter(), newFileName))
                return false;

            // The connections of a profile stay in the profile, whatever name was given.
            if (ProfileDataProvider is null)
            {
                Properties.OptionsConnectionsPage.Default.ConnectionFilePath = newFileName;
                UpdateCustomConsPathSetting(newFileName);
            }

            return true;
        }

        /// <summary>
        /// Save the currently loaded connections asynchronously
        /// </summary>
        /// <param name="propertyNameTrigger">
        /// Optional. The name of the property that triggered
        /// this save.
        /// </param>
        public void SaveConnectionsAsync(string propertyNameTrigger = "", ConnectionsSaveReason reason = ConnectionsSaveReason.Save)
        {
            if (_batchingSaves)
            {
                _saveAsyncRequested = true;
                _requestedReasons |= reason;
                return;
            }

            Thread t = new(() =>
            {
                lock (SaveLock)
                {
                    SaveConnections(ConnectionTreeModel, UsingDatabase, new SaveFilter(), ConnectionFileName, propertyNameTrigger: propertyNameTrigger, reason: reason);
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        /// <summary>
        /// Backs up the open connections file as it is when the program ends, when that is turned on.
        /// </summary>
        public void BackUpAtExit()
        {
            if (UsingDatabase || ProfileDataProvider is not null || !IsConnectionsFileLoaded || string.IsNullOrEmpty(ConnectionFileName))
                return;
            if (!BackupFiles.IsDue(ConnectionsSaveReason.Exit))
                return;

            try
            {
                new FileBackupCreator().CreateBackupFile(ConnectionFileName);
                new FileBackupPruner().PruneBackupFiles(ConnectionFileName, Properties.OptionsBackupPage.Default.BackupFileKeepCount);
            }
            catch (Exception ex)
            {
                // The rest of the exit, such as saving the options, does not depend on it.
                Runtime.MessageCollector.AddExceptionStackTrace("The connections file was not backed up at exit", ex, MessageClass.WarningMsg);
            }
        }

        public string GetStartupConnectionFileName()
        {
            /*
            if (Properties.OptionsBackupPage.Default.LoadConsFromCustomLocation == true && Properties.OptionsBackupPage.Default.BackupLocation != "")
            {
                return Properties.OptionsBackupPage.Default.BackupLocation;
            } else {
                return GetDefaultStartupConnectionFileName();
            }
            */
            if (Properties.OptionsConnectionsPage.Default.ConnectionFilePath != "")
            {
                return Properties.OptionsConnectionsPage.Default.ConnectionFilePath;
            }
            else
            {
                return GetDefaultStartupConnectionFileName();
            }
        }

        public string GetDefaultStartupConnectionFileName()
        {
            return Runtime.IsPortableEdition ? GetDefaultStartupConnectionFileNamePortableEdition() : GetDefaultStartupConnectionFileNameNormalEdition();
        }

        private void UpdateCustomConsPathSetting(string filename)
        {
            if (filename == GetDefaultStartupConnectionFileName())
            {
                Properties.OptionsBackupPage.Default.LoadConsFromCustomLocation = false;
            }
            else
            {
                Properties.OptionsBackupPage.Default.LoadConsFromCustomLocation = true;
            }
        }

        private string GetDefaultStartupConnectionFileNameNormalEdition()
        {
            string appDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SettingsFileInfo.DataFolderName, ConnectionsFileInfo.DefaultConnectionsFile);
            return File.Exists(appDataPath) ? appDataPath : GetDefaultStartupConnectionFileNamePortableEdition();
        }

        private string GetDefaultStartupConnectionFileNamePortableEdition()
        {
            return Path.Combine(ConnectionsFileInfo.DefaultConnectionsPath, ConnectionsFileInfo.DefaultConnectionsFile);
        }

        #region Events

        public event EventHandler<ConnectionsLoadedEventArgs> ConnectionsLoaded;
        public event EventHandler<ConnectionsSavedEventArgs> ConnectionsSaved;

        /// <summary>The user should decide what happens with the two versions of the open file. Can be raised on any thread.</summary>
        internal event EventHandler FileConflict;

        private void RaiseConnectionsLoadedEvent(Optional<ConnectionTreeModel> previousTreeModel, ConnectionTreeModel newTreeModel, bool previousSourceWasDatabase, bool newSourceIsDatabase, string newSourcePath)
        {
            ConnectionsLoaded?.Invoke(this, new ConnectionsLoadedEventArgs(previousTreeModel, newTreeModel, previousSourceWasDatabase, newSourceIsDatabase, newSourcePath));
        }

        private void RaiseConnectionsSavedEvent(ConnectionTreeModel modelThatWasSaved, bool previouslyUsingDatabase, bool usingDatabase, string connectionFileName)
        {
            ConnectionsSaved?.Invoke(this, new ConnectionsSavedEventArgs(modelThatWasSaved, previouslyUsingDatabase, usingDatabase, connectionFileName));
        }

        #endregion
    }
}