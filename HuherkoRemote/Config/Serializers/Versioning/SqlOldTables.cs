using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Gives tables of earlier versions the columns of the current one. The version alone does not say which are missing: the
    /// scripts and builds of the original project had several tables with the same version, and MySQL cannot take back half an
    /// upgrade. So the columns are compared. It only adds, renames and widens, and can be repeated.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class SqlOldTables
    {
        private readonly IDatabaseConnector _connector;
        private readonly DbTransaction _transaction;
        private readonly bool _isMySql;

        private SqlOldTables(IDatabaseConnector connector, DbTransaction transaction)
        {
            _connector = connector;
            _transaction = transaction;
            _isMySql = connector is MySqlDatabaseConnector;
        }

        public static void Complete(IDatabaseConnector connector)
        {
            // MySQL ends the transaction with the first change of a table.
            using DbTransaction transaction = connector.DbConnection().BeginTransaction();
            new SqlOldTables(connector, transaction).Complete();
            transaction.Commit();
        }

        /// <summary>The names of the columns of a table.</summary>
        public static HashSet<string> Columns(IDatabaseConnector connector, DbTransaction transaction = null, string table = "tblCons") =>
            new SqlOldTables(connector, transaction).ReadColumns(table).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        private void Complete()
        {
            if (_isMySql) Execute("SET SESSION sql_safe_updates = 0");

            // It was a number, which cannot hold the current version.
            if (!IsText(ReadColumns("tblRoot")["ConfVersion"].Type)) ChangeType("tblRoot", "ConfVersion", "varchar(15)", true);

            Dictionary<string, Column> existing = ReadColumns("tblCons");
            if (existing.ContainsKey("DomainName") && !existing.ContainsKey("Domain"))
            {
                Execute(_isMySql
                    ? "ALTER TABLE tblCons CHANGE COLUMN `DomainName` `Domain` varchar(512) DEFAULT NULL"
                    : "EXEC sp_rename 'dbo.tblCons.DomainName', 'Domain', 'COLUMN'");
                existing = ReadColumns("tblCons");
            }

            if (existing.TryGetValue("RedirectDiskDrives", out Column drives) && !IsText(drives.Type))
            {
                // Yes and no became a choice, with the same meaning as in connections files.
                ChangeType("tblCons", "RedirectDiskDrives", "varchar(32)", false);
                Execute($"UPDATE tblCons SET RedirectDiskDrives = CASE RedirectDiskDrives WHEN '0' THEN '{nameof(RDPDiskDrives.None)}' ELSE '{nameof(RDPDiskDrives.Local)}' END");
                existing = ReadColumns("tblCons");
            }

            DataRow defaults = DefaultValues();
            foreach ((string name, string type, bool required) in CurrentColumns())
            {
                string value = Literal(name, type, defaults);
                if (!existing.TryGetValue(name, out Column column))
                {
                    AddColumn(name, type, required, value);
                    continue;
                }

                if (required && column.IsNullable && name != "ConstantID")
                    Execute($"UPDATE tblCons SET {Quote(name)} = {value ?? "''"} WHERE {Quote(name)} IS NULL");
                Match length = Regex.Match(type, @"^varchar\((\d+)\)$");
                if (length.Success && IsText(column.Type) && column.Length > 0 && column.Length < int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture))
                    ChangeType("tblCons", name, type, !column.IsNullable);
            }

            UseConstantIdAsKey();
        }

        private void AddColumn(string name, string type, bool required, string value)
        {
            string definition = $"{Quote(name)} {type} {(required ? "NOT NULL" : "NULL")}{(value == null ? "" : $" DEFAULT {value}")}";
            Execute(_isMySql
                ? $"ALTER TABLE tblCons ADD COLUMN {definition}"
                : $"ALTER TABLE tblCons ADD {definition}{(value == null ? "" : " WITH VALUES")}");
        }

        private void ChangeType(string table, string column, string type, bool required) =>
            Execute($"ALTER TABLE {table} {(_isMySql ? "MODIFY" : "ALTER")} COLUMN {Quote(column)} {type} {(required ? "NOT NULL" : "NULL")}");

        /// <summary>Earlier tables had ID as the key, or none. Rows are found by ConstantID.</summary>
        private void UseConstantIdAsKey()
        {
            DataTable key = Query(_isMySql
                ? "SELECT constraint_name AS KeyName, column_name AS ColumnName FROM information_schema.key_column_usage WHERE table_schema = DATABASE() AND table_name = 'tblCons' AND constraint_name = 'PRIMARY'"
                : """
                  SELECT k.name AS KeyName, COL_NAME(c.object_id, c.column_id) AS ColumnName FROM sys.key_constraints k
                  JOIN sys.index_columns c ON c.object_id = k.parent_object_id AND c.index_id = k.unique_index_id
                  WHERE k.parent_object_id = OBJECT_ID('dbo.tblCons') AND k.type = 'PK'
                  """);
            if (key.Rows.Count == 1 && string.Equals((string)key.Rows[0]["ColumnName"], "ConstantID", StringComparison.OrdinalIgnoreCase))
                return;

            Execute($"UPDATE tblCons SET ConstantID = {(_isMySql ? "UUID()" : "LOWER(CONVERT(varchar(36), NEWID()))")} WHERE ConstantID IS NULL OR ConstantID = ''");
            if (_isMySql)
            {
                // The column that the server counts up has to stay the first one of some key.
                Execute($"ALTER TABLE tblCons {(key.Rows.Count > 0 ? "DROP PRIMARY KEY, " : "")}ADD PRIMARY KEY (`ConstantID`), ADD UNIQUE KEY (`ID`)");
                return;
            }

            if (key.Rows.Count > 0) Execute($"ALTER TABLE tblCons DROP CONSTRAINT {Quote((string)key.Rows[0]["KeyName"])}");
            ChangeType("tblCons", "ConstantID", "varchar(128)", true);
            Execute("ALTER TABLE tblCons ADD CONSTRAINT PK_tblCons PRIMARY KEY (ConstantID)");
        }

        /// <summary>The columns in the script for a new database.</summary>
        private IEnumerable<(string Name, string Type, bool Required)> CurrentColumns()
        {
            string script = SqlDatabaseMetaDataRetriever.CreateTablesSql(_connector);
            int start = script.IndexOf(_isMySql ? "`tblCons` (" : "[dbo].[tblCons] (", StringComparison.Ordinal);
            int end = script.IndexOf("\n)", start, StringComparison.Ordinal);
            return Regex.Matches(script[start..end], @"^\s*[\[`](\w+)[\]`] (\w+(?:\(\w+\))?)([^\r\n]*)", RegexOptions.Multiline)
                .Select(match => (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value.Contains("NOT NULL", StringComparison.Ordinal)))
                .ToList();
        }

        /// <summary>What a new connection has, for columns that must not be empty when they are read.</summary>
        private static DataRow DefaultValues() =>
            new DataTableSerializer(new SaveFilter(), new LegacyRijndaelCryptographyProvider(), "".ConvertToSecureString()).Serialize(new ConnectionInfo()).Rows[0];

        /// <returns>Null if the column can be NULL when it is read, which stands for "not known".</returns>
        private static string Literal(string name, string type, DataRow defaults)
        {
            if (ConnectionColumns.MayBeNull(name)) return null;
            if (name.StartsWith("Inherit", StringComparison.Ordinal)) return "0";

            object value = defaults.Table.Columns.Contains(name) ? defaults[name] : DBNull.Value;
            return value switch
            {
                bool flag => flag ? "1" : "0",
                int number => number.ToString(CultureInfo.InvariantCulture),
                string text when IsText(type) => $"'{text.Replace("'", "''")}'",
                _ => IsText(type) ? "''" : "0"
            };
        }

        private Dictionary<string, Column> ReadColumns(string table)
        {
            using DbCommand command = _connector.ParameterizedCommand(
                "SELECT column_name AS ColumnName, data_type AS DataType, is_nullable AS IsNullable, character_maximum_length AS TextLength FROM information_schema.columns WHERE table_name = @TableName AND "
                + (_isMySql ? "table_schema = @DatabaseName" : "table_catalog = @DatabaseName AND table_schema = 'dbo'"),
                ("@TableName", table),
                ("@DatabaseName", SqlDatabaseMetaDataRetriever.ResolveDatabaseName(_connector)));
            return Read(command).Rows.Cast<DataRow>().ToDictionary(
                row => (string)row["ColumnName"],
                row => new Column(
                    Convert.ToString(row["DataType"], CultureInfo.InvariantCulture),
                    Convert.ToString(row["IsNullable"], CultureInfo.InvariantCulture) == "YES",
                    row.IsNull("TextLength") ? 0 : Convert.ToInt64(row["TextLength"], CultureInfo.InvariantCulture)),
                StringComparer.OrdinalIgnoreCase);
        }

        private DataTable Query(string sql)
        {
            using DbCommand command = _connector.DbCommand(sql);
            return Read(command);
        }

        private DataTable Read(DbCommand command)
        {
            command.Transaction = _transaction;
            using DbDataReader reader = command.ExecuteReader();
            // Not DataTable.Load, which takes over constraints of the system tables.
            DataTable table = new();
            for (int i = 0; i < reader.FieldCount; i++) table.Columns.Add(reader.GetName(i), typeof(object));
            while (reader.Read())
            {
                object[] values = new object[reader.FieldCount];
                reader.GetValues(values);
                table.Rows.Add(values);
            }

            return table;
        }

        private void Execute(string sql)
        {
            using DbCommand command = _connector.DbCommand(sql);
            command.Transaction = _transaction;
            command.ExecuteNonQuery();
        }

        private string Quote(string name) => _isMySql ? $"`{name}`" : $"[{name}]";

        private static bool IsText(string type) => type.StartsWith("varchar", StringComparison.OrdinalIgnoreCase);

        private sealed record Column(string Type, bool IsNullable, long Length);
    }
}
