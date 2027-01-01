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
    /// <summary>
    /// The copies of tblCons and tblRoot that are made before the passwords are encrypted anew. They still have the earlier
    /// encryption, so they should not stay for longer than needed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlEncryptionBackup
    {
        private static readonly string[] Tables = ["tblCons", "tblRoot"];

        // MySQL can be set up to turn all names of tables into small letters.
        private static readonly Regex Name = new(@"^tbl(Cons|Root)_backup_\d{14}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The names of the copies that are in the database.</summary>
        public static IReadOnlyList<string> Find(IDatabaseConnector connector)
        {
            using DbCommand command = connector.ParameterizedCommand(
                "SELECT table_name AS TableName FROM information_schema.tables WHERE "
                + (connector is MySqlDatabaseConnector ? "table_schema = @DatabaseName" : "table_catalog = @DatabaseName AND table_schema = 'dbo'"),
                ("@DatabaseName", SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector)));
            using DbDataReader reader = command.ExecuteReader();
            List<string> names = [];
            while (reader.Read()) names.Add(reader.GetString(0));
            return names.Where(name => Name.IsMatch(name)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Deletes copies for good. No other table is accepted.</summary>
        public static void Delete(IDatabaseConnector connector, IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                if (!Name.IsMatch(name)) throw new ArgumentException($"{name} is not a copy of the connection list.", nameof(names));
                Execute(connector, null, $"DROP TABLE {name}");
            }
        }

        /// <summary>Names that are not used yet.</summary>
        public static IReadOnlyList<string> NewNames(IDatabaseConnector connector)
        {
            HashSet<string> existing = Find(connector).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (DateTime time = DateTime.UtcNow; ; time = time.AddSeconds(1))
            {
                string[] names = Tables.Select(table => $"{table}_backup_{time.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}").ToArray();
                if (!names.Any(existing.Contains)) return names;
            }
        }

        /// <summary>In MySQL, before the transaction, which would end with a new table.</summary>
        public static void CreateEmpty(IDatabaseConnector connector, IReadOnlyList<string> names)
        {
            if (connector is not MySqlDatabaseConnector) return;
            for (int i = 0; i < Tables.Length; i++) Execute(connector, null, $"CREATE TABLE {names[i]} LIKE {Tables[i]}");
        }

        /// <summary>Copies the rows, in the transaction that changes them afterwards.</summary>
        public static void Fill(IDatabaseConnector connector, IReadOnlyList<string> names, DbTransaction transaction)
        {
            for (int i = 0; i < Tables.Length; i++)
                Execute(connector, transaction, connector is MySqlDatabaseConnector
                    ? $"INSERT INTO {names[i]} SELECT * FROM {Tables[i]}"
                    : $"SELECT * INTO dbo.{names[i]} FROM dbo.{Tables[i]}");
        }

        private static void Execute(IDatabaseConnector connector, DbTransaction transaction, string sql)
        {
            using DbCommand command = connector.DbCommand(sql);
            command.Transaction = transaction;
            command.ExecuteNonQuery();
        }
    }
}
