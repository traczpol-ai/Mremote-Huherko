using System;
using System.Data.Common;
using System.Data.Odbc;
using System.Linq;
using System.Text.RegularExpressions;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    public static class DatabaseConnectorExtensions
    {
        /// <summary>
        /// Creates a command from text with parameters written as @Name. ODBC has none with a name, so for Microsoft
        /// SQL Server each becomes a "?", and its value is added in the order in which the text uses the names.
        /// </summary>
        /// <param name="sql">Our own text, never with values in it. An "@" stands only in front of a parameter.</param>
        public static DbCommand ParameterizedCommand(this IDatabaseConnector connector, string sql, params (string Name, object Value)[] parameters)
        {
            if (connector is not MSSqlDatabaseConnector)
            {
                DbCommand named = connector.DbCommand(sql);
                foreach ((string name, object value) in parameters)
                {
                    DbParameter parameter = named.CreateParameter();
                    parameter.ParameterName = name;
                    parameter.Value = value;
                    named.Parameters.Add(parameter);
                }

                return named;
            }

            DbCommand positional = connector.DbCommand("");
            positional.CommandText = Regex.Replace(sql, @"@\w+", match =>
            {
                object value = parameters.Single(parameter => parameter.Name == match.Value).Value;
                positional.Parameters.Add(OdbcParameterFor(value));
                return "?";
            });
            return positional;
        }

        /// <summary>Deletes all rows of one of our small tables.</summary>
        /// <param name="table">Our own name of a table, never a value from outside.</param>
        /// <param name="transaction">The transaction of the connection, if it has one.</param>
        public static void ClearTable(this IDatabaseConnector connector, string table, DbTransaction transaction)
        {
            // In MySQL, TRUNCATE ends the transaction.
            using DbCommand command = connector.DbCommand(transaction != null && connector is MySqlDatabaseConnector
                ? $"DELETE FROM {table}"
                : $"TRUNCATE TABLE {table}");
            command.Transaction = transaction;
            command.ExecuteNonQuery();
        }

        private static OdbcParameter OdbcParameterFor(object value) => value is DateTime
            // the precision of the type datetime; without it the driver refuses the milliseconds
            ? new OdbcParameter { OdbcType = OdbcType.DateTime, Precision = 23, Scale = 3, Value = value }
            : new OdbcParameter { Value = value ?? DBNull.Value };
    }
}
