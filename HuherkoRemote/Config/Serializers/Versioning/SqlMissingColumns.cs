using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DatabaseConnectors;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>Adds columns that a table does not have yet.</summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlMissingColumns
    {
        /// <summary>One statement, so that MySQL adds all columns or none. In MySQL an upgrade can end before the version is written.</summary>
        /// <param name="connector">The database</param>
        /// <param name="table">Our own name of a table</param>
        /// <param name="columns">The name and the definition of each column</param>
        /// <returns>Empty if the table has all of them.</returns>
        public static string Sql(IDatabaseConnector connector, string table, IEnumerable<(string Name, string Definition)> columns)
        {
            HashSet<string> existing = SqlOldTables.Columns(connector, table: table);
            string missing = string.Join(", ", columns.Where(column => !existing.Contains(column.Name)).Select(column => $"{column.Name} {column.Definition}"));
            if (missing.Length == 0) return "";
            return $"ALTER TABLE {table} ADD {(connector is MySqlDatabaseConnector ? $"({missing})" : missing)}";
        }

        public static void Add(IDatabaseConnector connector, string table, (string Name, string Definition)[] columns)
        {
            if (Sql(connector, table, columns).Length == 0) return;

            using DatabaseSetupLock setupLock = new(connector);
            string alter = Sql(connector, table, columns);
            if (alter.Length == 0) return;
            using DbCommand command = connector.DbCommand(alter);
            command.ExecuteNonQuery();
        }
    }
}
