using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Resources.Language;
using MySql.Data.MySqlClient;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// Creates the database, its tables and its user for an administrator, or checks the tables. Creating only ever adds what
    /// is missing. The names and the password cannot be parameters of these commands, so they are quoted here.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class DatabaseSetup(string type, string server, string database, string adminUser, string adminPassword,
                                        bool trustServerCertificate, DatabaseConnectionOptions options)
    {
        private bool IsMySql => type == "mysql";

        /// <summary>Compares the tables with those of this version, without changing anything.</summary>
        /// <returns>The result, in words for the user.</returns>
        internal string Verify()
        {
            using IDatabaseConnector connector = Connect(database);
            if (!SqlDatabaseMetaDataRetriever.DoesDbTableExist(connector, "tblRoot"))
                return Language.DatabaseSetupNoTables;

            string version = SqlDatabaseMetaDataRetriever.ReadMetaData(connector)?.ConfVersion.ToString() ?? "-";
            string[] missing = MissingColumns(connector);
            return missing.Length == 0
                ? string.Format(Language.DatabaseSetupComplete, version)
                : string.Format(Language.DatabaseSetupIncomplete, version, string.Join(", ", missing));
        }

        /// <param name="user">A login that gets the permissions the program needs, or empty.</param>
        /// <returns>What was done, in words for the user.</returns>
        internal string Create(string user, string password)
        {
            List<string> done = [];
            bool isNew;
            using (IDatabaseConnector connector = Connect(IsMySql ? "" : "master"))
            {
                isNew = Scalar(connector, IsMySql
                    ? "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = @Name"
                    : "SELECT COUNT(*) FROM sys.databases WHERE name = @Name", ("@Name", database)) == 0;
                if (isNew) Execute(connector, $"CREATE DATABASE {Name(database)}");
            }

            done.Add(string.Format(isNew ? Language.DatabaseSetupDatabaseCreated : Language.DatabaseSetupDatabaseExists, database));
            using (IDatabaseConnector connector = Connect(database))
            {
                // It creates the tables if there are none, and refuses a database with only some of them.
                new SqlDatabaseMetaDataRetriever().GetDatabaseMetaData(connector);
                done.Add(Language.DatabaseSetupTablesReady);
                if (!string.IsNullOrEmpty(user))
                    done.Add(string.Format(AddUser(connector, user, password) ? Language.DatabaseSetupUserCreated : Language.DatabaseSetupUserExists, user));
            }

            return string.Join(Environment.NewLine, done);
        }

        /// <returns>False if there is such a login already. Its password stays as it is.</returns>
        private bool AddUser(IDatabaseConnector connector, string user, string password)
        {
            bool isNew;
            if (IsMySql)
            {
                isNew = Scalar(connector, "SELECT COUNT(*) FROM mysql.user WHERE user = @Name AND host = '%'", ("@Name", user)) == 0;
                // The quotes below rely on the backslash, which a server can be told to take for an ordinary character.
                Execute(connector, "SET SESSION sql_mode = ''");
                string account = $"{MySqlText(user)}@'%'";
                if (isNew) Execute(connector, $"CREATE USER {account} IDENTIFIED BY {MySqlText(password)}");
                // In GRANT, the name of a database is a pattern.
                string pattern = Name(database.Replace(@"\", @"\\").Replace("_", @"\_").Replace("%", @"\%"));
                Execute(connector, $"GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, LOCK TABLES ON {pattern}.* TO {account}");
                return isNew;
            }

            isNew = Scalar(connector, "SELECT COUNT(*) FROM sys.server_principals WHERE name = @Name", ("@Name", user)) == 0;
            if (isNew) Execute(connector, $"CREATE LOGIN {Name(user)} WITH PASSWORD = {SqlText(password)}");
            if (Scalar(connector, "SELECT COUNT(*) FROM sys.database_principals WHERE name = @Name", ("@Name", user)) == 0)
                Execute(connector, $"CREATE USER {Name(user)} FOR LOGIN {Name(user)}");
            // Besides the rows, a save empties tables and a new version adds columns.
            foreach (string role in new[] { "db_datareader", "db_datawriter", "db_ddladmin" })
                Execute(connector, $"ALTER ROLE {role} ADD MEMBER {Name(user)}");
            return isNew;
        }

        internal static string[] MissingColumns(IDatabaseConnector connector)
        {
            using DbCommand command = connector.ParameterizedCommand(
                "SELECT table_name, column_name FROM information_schema.columns WHERE "
                + (connector is MSSqlDatabaseConnector ? "table_catalog = @Database AND table_schema = 'dbo'" : "table_schema = @Database"),
                ("@Database", SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector)));
            HashSet<string> present = new(StringComparer.OrdinalIgnoreCase);
            using (DbDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    present.Add($"{reader.GetString(0)}.{reader.GetString(1)}");

            return ExpectedColumns(SqlDatabaseMetaDataRetriever.CreateTablesSql(connector)).Where(column => !present.Contains(column)).ToArray();
        }

        /// <summary>The columns of our own script, each as table.column.</summary>
        internal static IEnumerable<string> ExpectedColumns(string createTablesSql)
        {
            string table = "";
            foreach (string line in createTablesSql.Split('\n'))
            {
                Match match = Regex.Match(line, @"^CREATE TABLE (?:IF NOT EXISTS )?(?:\[dbo\]\.)?[\[`](\w+)[\]`]");
                if (match.Success)
                {
                    table = match.Groups[1].Value;
                    continue;
                }

                match = Regex.Match(line, @"^\s+[\[`](\w+)[\]`]\s");
                if (match.Success) yield return $"{table}.{match.Groups[1].Value}";
            }
        }

        private IDatabaseConnector Connect(string name)
        {
            IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnector(type, server, name, adminUser, adminPassword, trustServerCertificate, options: options);
            try
            {
                connector.Connect();
                return connector;
            }
            catch
            {
                connector.Dispose();
                throw;
            }
        }

        private static long Scalar(IDatabaseConnector connector, string sql, params (string Name, object Value)[] parameters)
        {
            using DbCommand command = connector.ParameterizedCommand(sql, parameters);
            return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private static void Execute(IDatabaseConnector connector, string sql)
        {
            using DbCommand command = connector.DbCommand(sql);
            command.ExecuteNonQuery();
        }

        private string Name(string name) => IsMySql ? $"`{name.Replace("`", "``")}`" : $"[{name.Replace("]", "]]")}]";

        private static string SqlText(string text) => $"N'{text.Replace("'", "''")}'";

        private static string MySqlText(string text) => $"'{MySqlHelper.EscapeString(text)}'";
    }
}
