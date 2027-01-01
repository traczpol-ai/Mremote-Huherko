using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using System;
using System.Data.Common;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    [SupportedOSPlatform("windows")]
    public class SqlDatabaseVersionVerifier(IDatabaseConnector databaseConnector)
    {
        /// <summary>The version of the tables. It has nothing to do with the format of the connections files.</summary>
        public static readonly Version CurrentVersion = new(3, 3, 5);

        private static readonly Version FirstUpgradedVersion = new(2, 8);

        /// <summary>
        /// The fourth number of the version while every user has logins of their own. All other versions of the program take it
        /// for an unknown version: they show the list, but refuse to save. They would write the logins of their user into it.
        /// </summary>
        private const int PersonalLoginsRevision = 1;

        public static bool HasPersonalLogins(Version version) => version?.Revision == PersonalLoginsRevision;

        /// <summary>The current version, as it is written to a database.</summary>
        public static Version VersionFor(bool hasPersonalLogins) => hasPersonalLogins
            ? new Version(CurrentVersion.Major, CurrentVersion.Minor, Math.Max(CurrentVersion.Build, 0), PersonalLoginsRevision)
            : CurrentVersion;

        public static bool IsCurrent(Version version) => version.Equals(VersionFor(HasPersonalLogins(version)));

        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        /// <exception cref="TimeoutException">Another client is still upgrading the tables.</exception>
        public bool VerifyDatabaseVersion(Version dbVersion)
        {
            if (IsCurrent(dbVersion))
            {
                return true;
            }

            using DatabaseSetupLock setupLock = new(_databaseConnector);
            try
            {
                // Another client may have upgraded the tables before we got the lock. Doing it twice fails, or sets the version back.
                Version databaseVersion = SqlDatabaseMetaDataRetriever.ReadMetaData(_databaseConnector)?.ConfVersion ?? dbVersion;

                if (IsCurrent(databaseVersion))
                {
                    return true;
                }

                bool hasPersonalLogins = HasPersonalLogins(databaseVersion);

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
                    new SqlVersion332To333Upgrader(_databaseConnector),
                    new SqlVersion333To334Upgrader(_databaseConnector),
                    new SqlVersion334To335Upgrader(_databaseConnector),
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
                    // The upgrades know nothing of the setting.
                    if (hasPersonalLogins) WriteVersion(VersionFor(true));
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

        private void WriteVersion(Version version)
        {
            // The upgrades leave SQL_SAFE_UPDATES turned on in MySQL.
            using DbCommand command = _databaseConnector.ParameterizedCommand(
                (_databaseConnector is MySqlDatabaseConnector ? "SET SESSION sql_safe_updates = 0; " : "") + "UPDATE tblRoot SET ConfVersion = @Version",
                ("@Version", version.ToString()));
            command.ExecuteNonQuery();
        }
    }
}