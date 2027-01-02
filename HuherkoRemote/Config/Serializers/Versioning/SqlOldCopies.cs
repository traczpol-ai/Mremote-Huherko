// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    internal enum SqlOldCopyKind
    {
        /// <summary>See <see cref="SqlEncryptionBackup"/>: tblCons and tblRoot with the encryption of earlier versions</summary>
        EarlierEncryption,

        /// <summary>See <see cref="SqlPersonalLogins"/>: tblCons with the passwords for everyone</summary>
        SharedPasswords
    }

    /// <param name="Created">When it was made, in UTC. It is part of the names.</param>
    /// <param name="Tables">The names as the server gives them</param>
    internal sealed record SqlOldCopy(SqlOldCopyKind Kind, DateTime Created, IReadOnlyList<string> Tables)
    {
        /// <summary>The same for every computer and after every start</summary>
        public string Id => $"{Kind}-{Created.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// The copies with old passwords that this program has left in the database. They are only ever deleted at the request of a
    /// user, and only tables whose names have exactly the form that this program gives them.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlOldCopies
    {
        // MySQL can be set up to turn all names of tables into small letters.
        private static readonly Regex Name = new(@"^(?:tbl(?:Cons|Root)_backup_(?<time>[0-9]{14})|tblCons_shared_(?<time>[0-9]{17}))\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>All copies, the oldest first.</summary>
        public static IReadOnlyList<SqlOldCopy> Find(IDatabaseConnector connector)
        {
            if (!connector.IsConnected) connector.Connect();
            using DbCommand command = connector.ParameterizedCommand(
                "SELECT table_name AS TableName FROM information_schema.tables WHERE table_type = 'BASE TABLE' AND "
                + (connector is MySqlDatabaseConnector ? "table_schema = @DatabaseName" : "table_catalog = @DatabaseName AND table_schema = 'dbo'"),
                ("@DatabaseName", SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector)));
            using DbDataReader reader = command.ExecuteReader();
            List<string> names = [];
            while (reader.Read()) names.Add(reader.GetString(0));
            return Group(names);
        }

        /// <summary>The copies among these tables. All others are left out.</summary>
        internal static IReadOnlyList<SqlOldCopy> Group(IEnumerable<string> tables) => tables
            .Select(table => (Table: table, Copy: Parse(table)))
            .Where(item => item.Copy != null)
            .GroupBy(item => item.Copy.Value, item => item.Table)
            .Select(group => new SqlOldCopy(group.Key.Kind, group.Key.Created, group.Order(StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderBy(copy => copy.Created).ThenBy(copy => copy.Kind).ToList();

        /// <summary>
        /// Whether the list does without the copy: it has connections, and what the copy was made for is still in effect. If
        /// somebody has undone the change, they may need the copy.
        /// </summary>
        public static bool IsReplaced(IDatabaseConnector connector, SqlOldCopy copy)
        {
            using (DbCommand command = connector.DbCommand("SELECT COUNT(*) FROM tblCons"))
                if (Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 0) return false;
            return copy.Kind == SqlOldCopyKind.SharedPasswords
                ? SqlPersonalLogins.IsMarked(connector, null)
                : SqlDatabaseMetaDataRetriever.ReadMetaData(connector) is { HasEarlierEncryption: false };
        }

        /// <summary>
        /// Whether the user of the database may delete the tables. In MySQL, a permission that only comes from a role is not found.
        /// </summary>
        public static bool CanDelete(IDatabaseConnector connector, SqlOldCopy copy)
        {
            return copy.Tables.All(table =>
            {
                ThrowIfNotACopy(table);
                using DbCommand command = connector is MySqlDatabaseConnector
                    ? connector.ParameterizedCommand(MySqlPermission, ("@DatabaseName", SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector)), ("@TableName", table))
                    : connector.DbCommand($"SELECT CASE WHEN HAS_PERMS_BY_NAME(N'[dbo]', N'SCHEMA', N'ALTER') = 1 OR HAS_PERMS_BY_NAME(N'[dbo].[{table}]', N'OBJECT', N'CONTROL') = 1 THEN 1 ELSE 0 END");
                return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            });
        }

        // CURRENT_USER() is name@host, the other tables have 'name'@'host'. The name of a database in a permission can be a pattern.
        private const string MySqlPermission = """
            SELECT COUNT(*) FROM (
                SELECT GRANTEE FROM information_schema.USER_PRIVILEGES WHERE PRIVILEGE_TYPE = 'DROP'
                UNION ALL SELECT GRANTEE FROM information_schema.SCHEMA_PRIVILEGES WHERE PRIVILEGE_TYPE = 'DROP' AND @DatabaseName LIKE TABLE_SCHEMA
                UNION ALL SELECT GRANTEE FROM information_schema.TABLE_PRIVILEGES WHERE PRIVILEGE_TYPE = 'DROP' AND TABLE_SCHEMA = @DatabaseName AND TABLE_NAME = @TableName
            ) AS permissions
            WHERE REPLACE(GRANTEE, '''', '') = REPLACE(CURRENT_USER(), '''', '')
            """;

        /// <summary>Deletes one copy for good. What somebody else has deleted meanwhile is not an error.</summary>
        public static void Delete(IDatabaseConnector connector, SqlOldCopy copy)
        {
            foreach (string table in copy.Tables) ThrowIfNotACopy(table);
            HashSet<string> existing = Find(connector).SelectMany(other => other.Tables).ToHashSet(StringComparer.Ordinal);
            foreach (string table in copy.Tables.Where(existing.Contains))
            {
                using DbCommand command = connector.DbCommand(connector is MySqlDatabaseConnector ? $"DROP TABLE `{table}`" : $"DROP TABLE [dbo].[{table}]");
                command.ExecuteNonQuery();
            }
        }

        private static void ThrowIfNotACopy(string table)
        {
            if (Parse(table) == null) throw new ArgumentException($"{table} is not a copy of the connection list.", nameof(table));
        }

        private static (SqlOldCopyKind Kind, DateTime Created)? Parse(string table)
        {
            string time = Name.Match(table).Groups["time"].Value;
            bool isShared = time.Length == 17;
            return DateTime.TryParseExact(time, isShared ? "yyyyMMddHHmmssfff" : "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime created)
                ? (isShared ? SqlOldCopyKind.SharedPasswords : SqlOldCopyKind.EarlierEncryption, created)
                : null;
        }
    }
}
