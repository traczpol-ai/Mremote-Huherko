using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    public class SqlConnectionsSaver(SaveFilter saveFilter, ISerializer<IEnumerable<LocalConnectionPropertiesModel>, string> localPropertieSerializer, IDataProvider<string> localPropertiesDataProvider) : ISaver<ConnectionTreeModel>
    {
        private readonly SaveFilter _saveFilter = saveFilter ?? throw new ArgumentNullException(nameof(saveFilter));
        private readonly ISerializer<IEnumerable<LocalConnectionPropertiesModel>, string> _localPropertiesSerializer = localPropertieSerializer.ThrowIfNull(nameof(localPropertieSerializer));
        private readonly IDataProvider<string> _dataProvider = localPropertiesDataProvider.ThrowIfNull(nameof(localPropertiesDataProvider));

        /// <summary>
        /// The master password that the stored list must have now, or null for any. If another user has changed it meanwhile, nothing
        /// is saved.
        /// </summary>
        internal SecureString ExpectedKey { get; init; }

        public void Save(ConnectionTreeModel connectionTreeModel, string propertyNameTrigger = "")
        {
            RootNodeInfo rootTreeNode = connectionTreeModel.RootNodes.OfType<RootNodeInfo>().First();

            UpdateLocalConnectionProperties(rootTreeNode);

            if (PropertyIsLocalOnly(propertyNameTrigger))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, $"Property {propertyNameTrigger} is local only. Not saving to database.");
                return;
            }

            if (SqlUserIsReadOnly())
            {
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, "Trying to save connection tree but the SQL read only checkbox is checked, aborting!");
                return;
            }

            using (IDatabaseConnector dbConnector = DatabaseConnectorFactory.DatabaseConnectorFromSettings())
            {
                dbConnector.Connect();
                SqlDatabaseVersionVerifier databaseVersionVerifier = new(dbConnector);
                SqlDatabaseMetaDataRetriever metaDataRetriever = new();
                SqlConnectionListMetaData metaData = metaDataRetriever.GetDatabaseMetaData(dbConnector);

                // Without a root row (as in a new database) nothing names the version. The save itself writes the row.
                if (metaData == null)
                {
                    if (!metaDataRetriever.HasCurrentTables(dbConnector))
                        throw new InvalidOperationException(Language.ErrorDatabaseIncomplete);
                    SqlDatabaseMetaDataRetriever.AddMissingColumns(dbConnector);
                }
                else if (!databaseVersionVerifier.VerifyDatabaseVersion(metaData.ConfVersion))
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.ErrorConnectionListSaveFailed);
                    return;
                }

                // The list was loaded for one or the other. The logins in it would go to the wrong place.
                if (SqlPersonalLogins.ReadDatabaseId(dbConnector) != rootTreeNode.PersonalLoginsDatabaseId)
                    throw new InvalidOperationException(Language.ErrorLoginModeChanged);
                bool isMarked = SqlPersonalLogins.IsMarked(dbConnector, null);

                ConnectionListIdentity list = ConnectionListIdentity.ForDatabase();
                SqlListMark.Mark mark = null;
                ConnectionListLock.Run(dbConnector, transaction =>
                {
                    if (SqlPersonalLogins.IsMarked(dbConnector, transaction) != isMarked)
                        throw new InvalidOperationException(Language.ErrorLoginModeChanged);

                    // Read again under the lock: another client may have changed the encryption or the master password since.
                    SqlConnectionListMetaData current = SqlDatabaseMetaDataRetriever.ReadMetaData(dbConnector, transaction);
                    if (current != null && current.ConfVersion != SqlDatabaseVersionVerifier.VersionFor(isMarked))
                        throw new InvalidOperationException(string.Format(Language.ErrorBadDatabaseVersion, current.ConfVersion, GeneralAppInfo.ProductName));

                    using SecureString key = rootTreeNode.PasswordString.ConvertToSecureString();
                    ICryptographyProvider cryptoProvider = current == null ? SqlCryptographyProvider.CreateNew() : SqlCryptographyProvider.For(current);
                    bool isSameKey = current != null && SqlCryptographyProvider.IsKeyOf(current, cryptoProvider, key);
                    if (ExpectedKey != null && current != null && !SqlCryptographyProvider.IsKeyOf(current, cryptoProvider, ExpectedKey))
                        throw new MasterPasswordRequiredException(Language.ErrorSqlMasterPasswordSetByOther);
                    ICryptographyProvider storedProvider = cryptoProvider;
                    // A new master password gets a new salt. A list with the encryption of earlier versions keeps it.
                    if (current != null && !isSameKey && !current.HasEarlierEncryption)
                        cryptoProvider = SqlCryptographyProvider.CreateNew();

                    UpdateConnectionsTable(rootTreeNode, dbConnector, transaction, cryptoProvider, key, isSameKey, ExpectedKey == null ? null : IsUnreadable);

                    bool IsUnreadable(string stored, string constantId, string column)
                    {
                        try
                        {
                            SqlCryptographyProvider.DecryptSecret(storedProvider, stored, ExpectedKey, constantId, column);
                            return false;
                        }
                        catch (EncryptionException)
                        {
                            return true;
                        }
                    }

                    // Last, because other clients cannot even look for a table that is being truncated until the commit.
                    mark = null;
                    if (SqlListMark.IsPossible(cryptoProvider, key))
                    {
                        SqlListMark.Mark before = isSameKey ? SqlListMark.Read(storedProvider.Decrypt(current.Protected, key)) : null;
                        mark = SqlListMark.Next(dbConnector, transaction, rootTreeNode.PersonalLoginsDatabaseId, before, rootTreeNode.DatabaseMark, list,
                                                rootTreeNode.Content == ConnectionListContent.Changed);
                    }

                    metaDataRetriever.WriteDatabaseMetaData(rootTreeNode, dbConnector, cryptoProvider, transaction, mark == null ? "" : SqlListMark.Write(mark));
                    UpdateUpdatesTable(dbConnector, transaction);
                });

                if (mark != null)
                {
                    rootTreeNode.DatabaseMark = mark;
                    SqlListMemory.Remember(list, mark.ListId, mark.Save);
                }
            }

            Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, "Saved connections to database");
            DefaultKeyWarning.ForDatabase(connectionTreeModel, Runtime.MessageCollector);
        }

        /// <summary>
        /// Determines if a given property name should be only saved
        /// locally.
        /// </summary>
        /// <param name="property">
        /// The name of the property that triggered the save event
        /// </param>
        /// <returns></returns>
        private bool PropertyIsLocalOnly(string property)
        {
            return property == nameof(ConnectionInfo.OpenConnections) ||
                   property == nameof(ContainerInfo.IsExpanded) ||
                   property == nameof(ContainerInfo.Favorite);
        }

        private void UpdateLocalConnectionProperties(ContainerInfo rootNode)
        {
            IEnumerable<LocalConnectionPropertiesModel> a = rootNode.GetRecursiveChildList().Select(info => new LocalConnectionPropertiesModel
            {
                ConnectionId = info.ConstantID,
                Connected = info.BelongsToSession,
                Expanded = info is ContainerInfo c && c.IsExpanded,
                Favorite = info.Favorite,
            });

            string serializedProperties = _localPropertiesSerializer.Serialize(a);
            _dataProvider.Save(serializedProperties);
            Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg, "Saved local connection properties");
        }

        private void UpdateConnectionsTable(RootNodeInfo rootTreeNode, IDatabaseConnector databaseConnector, DbTransaction transaction,
                                            ICryptographyProvider cryptoProvider, SecureString key, bool isSameKey, Func<string, string, string, bool> isUnreadable)
        {
            SqlDataProvider dataProvider = new(databaseConnector);
            DataTable currentDataTable = dataProvider.Load(transaction);

            DataTableSerializer serializer = new(_saveFilter, cryptoProvider, key, rootTreeNode.PersonalLoginsDatabaseId != null) { HasStoredSecretsOfThisKey = isSameKey, IsUnreadable = isUnreadable };
            serializer.SetSourceDataTable(currentDataTable);

            DataTable dataTable = serializer.Serialize(rootTreeNode);
            
            dataProvider.Save(dataTable, transaction);
        }

        internal static void UpdateUpdatesTable(IDatabaseConnector databaseConnector, DbTransaction transaction)
        {
            databaseConnector.ClearTable("tblUpdate", transaction);
            // Not MiscTools.DBTimeStampNow(): the driver sends a MySqlDateTime as text in the format of Windows, which MySQL refuses.
            using DbCommand dbQuery = databaseConnector.ParameterizedCommand("INSERT INTO tblUpdate (LastUpdate) VALUES(@LastUpdate)",
                ("@LastUpdate", DateTime.UtcNow));
            dbQuery.Transaction = transaction;
            dbQuery.ExecuteNonQuery();
        }

        private bool SqlUserIsReadOnly()
        {
            return Properties.OptionsDBsPage.Default.SQLReadOnly;
        }
    }
}