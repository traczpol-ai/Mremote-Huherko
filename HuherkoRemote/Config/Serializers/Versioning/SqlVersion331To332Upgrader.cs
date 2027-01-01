using System;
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
        private static readonly (string Name, string Definition)[] Added =
            [("KdfAlgorithm", "varchar(32) NULL"), ("KdfIterations", "int NULL"), ("KdfSalt", "varchar(64) NULL"), ("CipherMode", "varchar(16) NULL")];

        private readonly Version _version = new(3, 3, 2);
        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        public bool CanUpgrade(Version currentVersion)
        {
            return currentVersion < _version;
        }

        public Version Upgrade()
        {
            string alter = SqlMissingColumns.Sql(_databaseConnector, "tblRoot", Added);
            return SqlVersionUpgradeExecutor.Upgrade(_databaseConnector, _version, alter, alter);
        }

        /// <summary>For a tblRoot without a row, which does not say its version.</summary>
        internal static void AddMissingColumns(IDatabaseConnector connector) => SqlMissingColumns.Add(connector, "tblRoot", Added);
    }
}
