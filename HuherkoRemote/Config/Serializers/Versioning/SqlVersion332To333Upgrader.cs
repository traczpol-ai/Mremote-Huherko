using System;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DatabaseConnectors;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Gives tblCons the columns for the fields that users define. The version has to change, because clients for 3.3.2 do not
    /// read them, and would leave them empty in every connection that they add or change. They refuse to save to a database
    /// with a version that they do not know.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class SqlVersion332To333Upgrader(IDatabaseConnector databaseConnector) : IVersionUpgrader
    {
        private readonly Version _version = new(3, 3, 3);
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
            ? [("UserFields", "longtext NULL"), ("InheritUserFields", "tinyint NOT NULL DEFAULT 0")]
            : [("UserFields", "varchar(max) NULL"), ("InheritUserFields", "bit NOT NULL DEFAULT 0")];
    }
}
