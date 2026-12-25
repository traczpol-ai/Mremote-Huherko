using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Text.RegularExpressions;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Messages;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    internal static class SqlVersionUpgradeExecutor
    {
        public static Version Upgrade(IDatabaseConnector databaseConnector, Version version, string msSqlAlter, string mySqlAlter)
        {
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Upgrading database to version {version}.");

            const string mySqlUpdate = @"SET SQL_SAFE_UPDATES=0; UPDATE tblRoot SET ConfVersion=?; SET SQL_SAFE_UPDATES=1;";
            const string msSqlUpdate = @"UPDATE tblRoot SET ConfVersion=@confVersion;";

            HashSet<string> columns = SqlOldTables.Columns(databaseConnector);
            msSqlAlter = WithoutExistingColumns(msSqlAlter, columns);
            mySqlAlter = WithoutExistingColumns(mySqlAlter, columns);

            using DbTransaction sqlTran = databaseConnector.DbConnection().BeginTransaction(System.Data.IsolationLevel.Serializable);
            DbCommand dbCommand;
            if (databaseConnector.GetType() == typeof(MSSqlDatabaseConnector))
            {
                Execute(msSqlAlter, sqlTran);
                dbCommand = databaseConnector.ParameterizedCommand(msSqlUpdate, ("@confVersion", version.ToString()));
                dbCommand.Transaction = sqlTran;
            }
            else if (databaseConnector.GetType() == typeof(MySqlDatabaseConnector))
            {
                Execute(mySqlAlter, sqlTran);
                dbCommand = databaseConnector.DbCommand(mySqlUpdate);
                dbCommand.Transaction = sqlTran;
                DbParameter pConfVersion = dbCommand.CreateParameter();
                pConfVersion.ParameterName = "confVersion";
                pConfVersion.Value = version.ToString();
                pConfVersion.DbType = System.Data.DbType.String;
                pConfVersion.Direction = System.Data.ParameterDirection.Input;
                dbCommand.Parameters.Add(pConfVersion);
            }
            else
            {
                throw new NotSupportedException("Unknown database back-end");
            }

            dbCommand.ExecuteNonQuery();
            sqlTran.Commit();

            return version;

            void Execute(string script, DbTransaction transaction)
            {
                if (string.IsNullOrWhiteSpace(script)) return;
                using DbCommand command = databaseConnector.DbCommand(script);
                command.Transaction = transaction;
                command.ExecuteNonQuery();
            }
        }

        /// <summary>Leaves out the statements that add a column that is there already, see <see cref="SqlOldTables"/>.</summary>
        internal static string WithoutExistingColumns(string script, HashSet<string> columns) =>
            Regex.Replace(script, @"ALTER TABLE tblCons ADD (?:COLUMN )?[`\[]?(\w+)[`\]]? [^;]*;", match => columns.Contains(match.Groups[1].Value) ? "" : match.Value);
    }
}
