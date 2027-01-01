using System;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DatabaseConnectors;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Gives tblCons the columns for the login with Microsoft Entra. The version has to change, because clients for 3.3.3 do not
    /// read them: they would turn the login off in every connection that they add or change, and send a password instead. They
    /// refuse to save to a database with a version that they do not know.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class SqlVersion333To334Upgrader(IDatabaseConnector databaseConnector) : IVersionUpgrader
    {
        private readonly Version _version = new(3, 3, 4);
        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        public bool CanUpgrade(Version currentVersion)
        {
            return currentVersion < _version;
        }

        public Version Upgrade()
        {
            string alter = SqlMissingColumns.Sql(_databaseConnector, "tblCons", Added(_databaseConnector));
            return SqlVersionUpgradeExecutor.Upgrade(_databaseConnector, _version, alter, alter);
        }

        /// <summary>For a tblRoot without a row, which does not say its version.</summary>
        internal static void AddMissingColumns(IDatabaseConnector connector) => SqlMissingColumns.Add(connector, "tblCons", Added(connector));

        private static (string Name, string Definition)[] Added(IDatabaseConnector connector) => connector is MySqlDatabaseConnector
            ? [("UseEntraSso", "tinyint NULL"), ("InheritUseEntraSso", "tinyint NOT NULL DEFAULT 0")]
            : [("UseEntraSso", "bit NULL"), ("InheritUseEntraSso", "bit NOT NULL DEFAULT 0")];
    }
}
