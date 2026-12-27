using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DatabaseConnectors;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Gives tblRoot the columns that describe the encryption of the passwords. They stay empty, and the passwords as they are:
    /// changing them needs the consent of the user, see <see cref="SqlEncryptionUpgrade"/>. The version has to change, because
    /// clients for 3.3.1 write tblRoot without these columns, and the passwords could not be decrypted any more. They refuse to
    /// save to a database with a version that they do not know.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class SqlVersion331To332Upgrader(IDatabaseConnector databaseConnector) : IVersionUpgrader
    {
        private static readonly (string Name, string Type)[] Added =
            [("KdfAlgorithm", "varchar(32)"), ("KdfIterations", "int"), ("KdfSalt", "varchar(64)"), ("CipherMode", "varchar(16)")];

        private readonly Version _version = new(3, 3, 2);
        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        public bool CanUpgrade(Version currentVersion)
        {
            return currentVersion < _version;
        }

        public Version Upgrade()
        {
            string alter = MissingColumns(_databaseConnector);
            return SqlVersionUpgradeExecutor.Upgrade(_databaseConnector, _version, alter, alter);
        }

        /// <summary>For a tblRoot without a row, which does not say its version.</summary>
        internal static void AddMissingColumns(IDatabaseConnector connector)
        {
            if (MissingColumns(connector).Length == 0) return;

            using DatabaseSetupLock setupLock = new(connector);
            string alter = MissingColumns(connector);
            if (alter.Length == 0) return;
            using DbCommand command = connector.DbCommand(alter);
            command.ExecuteNonQuery();
        }

        /// <summary>One statement, so that MySQL adds all columns or none. In MySQL an upgrade can end before the version is written.</summary>
        private static string MissingColumns(IDatabaseConnector connector)
        {
            HashSet<string> existing = SqlOldTables.Columns(connector, table: "tblRoot");
            string[] missing = Added.Where(column => !existing.Contains(column.Name)).Select(column => $"{column.Name} {column.Type} NULL").ToArray();
            return missing.Length == 0 ? "" : $"ALTER TABLE tblRoot ADD {(connector is MySqlDatabaseConnector ? $"({string.Join(", ", missing)})" : string.Join(", ", missing))}";
        }
    }
}
