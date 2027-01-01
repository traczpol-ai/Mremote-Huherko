// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    /// <summary>
    /// Whether the logins in the list are for everyone, or every user has logins of their own. It is a setting of the whole
    /// database and is stored twice: the version in tblRoot has a fourth number, so that programs that do not know the
    /// setting refuse to save, and a table of its own, which they leave alone, has the ID of the database.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlPersonalLogins
    {
        internal const string TableName = "tblHuherkoSettings";
        internal const string BackupPrefix = "tblCons_shared_";

        private const string DatabaseId = "DatabaseId";
        private const string Logins = "Logins";
        private const string Personal = "Personal";
        private const string Shared = "Shared";

        /// <summary>The columns with passwords for everyone. The user names stay, as a suggestion.</summary>
        private static readonly string[] Passwords = ["Password", "RDGatewayPassword", "RDGatewayAccessToken", "VNCProxyPassword"];

        /// <returns>The ID of the database if every user has logins of their own, otherwise null</returns>
        /// <exception cref="InvalidOperationException">
        /// Every user has logins of their own, but the ID cannot be read, for example without the permission for the table.
        /// </exception>
        public static string ReadDatabaseId(IDatabaseConnector connector) => ConnectionListLock.RetryAfterDeadlock(() =>
        {
            bool isMarked = IsMarked(connector, null);
            // A table that the user has no permission for looks like one that does not exist.
            Dictionary<string, string> settings = SqlDatabaseMetaDataRetriever.DoesDbTableExist(connector, TableName) ? ReadSettings(connector, null) : [];
            if (!isMarked && settings.GetValueOrDefault(Logins) != Personal) return null;
            return settings.GetValueOrDefault(DatabaseId) is { Length: > 0 } id ? id : throw new InvalidOperationException(Language.PersonalLoginsSettingUnreadable);
        });

        /// <summary>Whether the version in tblRoot says that every user has logins of their own.</summary>
        public static bool IsMarked(IDatabaseConnector connector, DbTransaction transaction)
        {
            using DbCommand command = connector.DbCommand("SELECT ConfVersion FROM tblRoot");
            command.Transaction = transaction;
            return Version.TryParse(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture), out Version version)
                && SqlDatabaseVersionVerifier.HasPersonalLogins(version);
        }

        /// <summary>From now on every user has logins of their own.</summary>
        /// <param name="deletePasswords">Whether to delete the passwords for everyone. They are copied within the database first.</param>
        /// <param name="key">The master password, which the mark of the list needs</param>
        /// <returns>The name of the table with the copy, or null</returns>
        public static string TurnOn(IDatabaseConnector connector, bool deletePasswords, SecureString key = null)
        {
            bool isMySql = connector is MySqlDatabaseConnector;
            ThrowIfOtherVersion(connector);
            CreateSettingsTable(connector, isMySql);

            string backup = deletePasswords ? BackupPrefix + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) : null;
            // In MySQL, a new table would end the transaction with the lock.
            if (backup != null && isMySql) Execute(connector, null, $"CREATE TABLE {backup} LIKE tblCons");
            try
            {
                ConnectionListLock.Run(connector, transaction => SqlListMark.KeepMark(connector, transaction, key, () => LoginMode(connector, transaction), () =>
                {
                    if (backup != null) DeletePasswords(connector, transaction, backup, isMySql);
                    if (!ReadSettings(connector, transaction).ContainsKey(DatabaseId))
                        WriteSetting(connector, transaction, DatabaseId, Guid.NewGuid().ToString());
                    Write(connector, transaction, true);
                }));
            }
            catch when (backup != null && isMySql)
            {
                DropUnusedBackup(connector, backup);
                throw;
            }

            return backup;
        }

        /// <summary>From now on the logins in the database are used by everyone again.</summary>
        /// <param name="key">The master password, which the mark of the list needs</param>
        public static void TurnOff(IDatabaseConnector connector, SecureString key = null)
        {
            ThrowIfOtherVersion(connector);
            CreateSettingsTable(connector, connector is MySqlDatabaseConnector);
            ConnectionListLock.Run(connector, transaction => SqlListMark.KeepMark(connector, transaction, key,
                () => LoginMode(connector, transaction), () => Write(connector, transaction, false)));
        }

        /// <summary>As <see cref="ReadDatabaseId"/>, under the lock. The table of the settings is there.</summary>
        private static string LoginMode(IDatabaseConnector connector, DbTransaction transaction)
        {
            Dictionary<string, string> settings = ReadSettings(connector, transaction);
            return IsMarked(connector, transaction) || settings.GetValueOrDefault(Logins) == Personal ? settings.GetValueOrDefault(DatabaseId) ?? "" : null;
        }

        /// <summary>The version is written, so a database of a later version would look like one of this version.</summary>
        private static void ThrowIfOtherVersion(IDatabaseConnector connector)
        {
            SqlConnectionListMetaData metaData = new SqlDatabaseMetaDataRetriever().GetDatabaseMetaData(connector);
            if (metaData == null || !new SqlDatabaseVersionVerifier(connector).VerifyDatabaseVersion(metaData.ConfVersion))
                throw new InvalidOperationException(Language.ErrorConnectionListSaveFailed);
        }

        private static void Write(IDatabaseConnector connector, DbTransaction transaction, bool isPersonal)
        {
            WriteSetting(connector, transaction, Logins, isPersonal ? Personal : Shared);
            Execute(connector, transaction, "UPDATE tblRoot SET ConfVersion = @Version", ("@Version", SqlDatabaseVersionVerifier.VersionFor(isPersonal).ToString()));
            // So that the other clients load the list again.
            SqlConnectionsSaver.UpdateUpdatesTable(connector, transaction);
        }

        private static void DeletePasswords(IDatabaseConnector connector, DbTransaction transaction, string backup, bool isMySql)
        {
            if (isMySql)
            {
                Execute(connector, transaction, $"DELETE FROM {backup}");
                Execute(connector, transaction, $"INSERT INTO {backup} SELECT * FROM tblCons");
            }
            else
            {
                Execute(connector, transaction, $"SELECT * INTO [dbo].[{backup}] FROM tblCons");
            }

            if (Count(connector, transaction, backup) != Count(connector, transaction, "tblCons"))
                throw new InvalidOperationException($"The copy {backup} is not complete.");
            Execute(connector, transaction, $"UPDATE tblCons SET {string.Join(", ", Array.ConvertAll(Passwords, column => $"{column} = ''"))}");
        }

        private static void DropUnusedBackup(IDatabaseConnector connector, string backup)
        {
            try
            {
                if (connector.IsConnected) Execute(connector, null, $"DROP TABLE {backup}");
            }
            catch (DbException ex)
            {
                // The passwords are still where they were, so the first error is the one to show.
                Runtime.MessageCollector.AddExceptionMessage($"The table {backup} was not removed", ex, MessageClass.WarningMsg);
            }
        }

        private static void CreateSettingsTable(IDatabaseConnector connector, bool isMySql)
        {
            using DatabaseSetupLock setupLock = new(connector);
            Execute(connector, null, isMySql
                ? $"CREATE TABLE IF NOT EXISTS {TableName} (SettingName varchar(64) NOT NULL PRIMARY KEY, SettingValue varchar(256) NOT NULL) ENGINE=InnoDB DEFAULT CHARSET=latin1"
                : $"IF OBJECT_ID(N'[dbo].[{TableName}]') IS NULL CREATE TABLE [dbo].[{TableName}] ([SettingName] varchar(64) NOT NULL PRIMARY KEY, [SettingValue] varchar(256) NOT NULL)");
        }

        private static Dictionary<string, string> ReadSettings(IDatabaseConnector connector, DbTransaction transaction)
        {
            using DbCommand command = connector.DbCommand($"SELECT SettingName, SettingValue FROM {TableName}");
            command.Transaction = transaction;
            using DbDataReader reader = command.ExecuteReader();
            Dictionary<string, string> settings = [];
            while (reader.Read()) settings[reader.GetString(0)] = reader.GetString(1);
            return settings;
        }

        private static void WriteSetting(IDatabaseConnector connector, DbTransaction transaction, string name, string value)
        {
            Execute(connector, transaction, $"DELETE FROM {TableName} WHERE SettingName = @Name", ("@Name", name));
            Execute(connector, transaction, $"INSERT INTO {TableName} (SettingName, SettingValue) VALUES (@Name, @Value)", ("@Name", name), ("@Value", value));
        }

        private static long Count(IDatabaseConnector connector, DbTransaction transaction, string table)
        {
            using DbCommand command = connector.DbCommand($"SELECT COUNT(*) FROM {table}");
            command.Transaction = transaction;
            return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private static void Execute(IDatabaseConnector connector, DbTransaction transaction, string sql, params (string Name, object Value)[] parameters)
        {
            using DbCommand command = connector.ParameterizedCommand(sql, parameters);
            command.Transaction = transaction;
            command.ExecuteNonQuery();
        }
    }
}
