using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using System;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    [SupportedOSPlatform("windows")]
    public class SqlDatabaseVersionVerifier(IDatabaseConnector databaseConnector)
    {
        /// <summary>The version of the tables. It has nothing to do with the format of the connections files.</summary>
        public static readonly Version CurrentVersion = new(3, 3, 2);

        private static readonly Version FirstUpgradedVersion = new(2, 8);

        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        /// <exception cref="TimeoutException">Another client is still upgrading the tables.</exception>
        public bool VerifyDatabaseVersion(Version dbVersion)
        {
            if (dbVersion.Equals(CurrentVersion))
            {
                return true;
            }

            using DatabaseSetupLock setupLock = new(_databaseConnector);
            try
            {
                // Another client may have upgraded the tables before we got the lock. Doing it twice fails, or sets the version back.
                Version databaseVersion = SqlDatabaseMetaDataRetriever.ReadMetaData(_databaseConnector)?.ConfVersion ?? dbVersion;

                if (databaseVersion.Equals(CurrentVersion))
                {
                    return true;
                }

                if (databaseVersion < CurrentVersion)
                {
                    SqlOldTables.Complete(_databaseConnector);
                    // The upgrades up to this version only added columns.
                    if (databaseVersion < FirstUpgradedVersion) databaseVersion = FirstUpgradedVersion;
                }

                IVersionUpgrader[] dbUpgraders = new IVersionUpgrader[]
                {
                    new SqlVersion28To29Upgrader(_databaseConnector),
                    new SqlVersion29To30Upgrader(_databaseConnector),
                    new SqlVersion30To31Upgrader(_databaseConnector),
                    new SqlVersion31To32Upgrader(_databaseConnector),
                    new SqlVersion32To33Upgrader(_databaseConnector),
                    new SqlVersion33To331Upgrader(_databaseConnector),
                    new SqlVersion331To332Upgrader(_databaseConnector),
                };

                foreach (IVersionUpgrader upgrader in dbUpgraders)
                {
                    if (upgrader.CanUpgrade(databaseVersion))
                    {
                        databaseVersion = upgrader.Upgrade();
                    }
                }

                // DB is at the highest current supported version
                if (databaseVersion.CompareTo(CurrentVersion) == 0)
                {
                    return true;
                }

                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.ErrorBadDatabaseVersion, databaseVersion, GeneralAppInfo.ProductName));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, string.Format(Language.ErrorVerifyDatabaseVersionFailed, ex.Message));
            }

            return false;
        }
    }
}