using System;
using System.Data;
using System.Data.Odbc;
using mRemoteNG.Config.DatabaseConnectors;
using mRemoteNG.Messages;
using mRemoteNG.App;
using MySql.Data.MySqlClient;
using System.Runtime.Versioning;

namespace mRemoteNG.Config.DataProviders
{
    [SupportedOSPlatform("windows")]
    public class SqlDataProvider(IDatabaseConnector databaseConnector) : IDataProvider<DataTable>
    {
        public IDatabaseConnector DatabaseConnector { get; } = databaseConnector;

        public DataTable Load()
        {
            DataTable dataTable = new();
            System.Data.Common.DbCommand dbQuery = DatabaseConnector.DbCommand("SELECT * FROM tblCons ORDER BY PositionID ASC");
            DatabaseConnector.AssociateItemToThisConnector(dbQuery);
            if (!DatabaseConnector.IsConnected)
                OpenConnection();
            System.Data.Common.DbDataReader dbDataReader = dbQuery.ExecuteReader(CommandBehavior.CloseConnection);

            if (dbDataReader.HasRows)
                dataTable.Load(dbDataReader);
            dbDataReader.Close();
            return dataTable;
        }

        public void Save(DataTable dataTable)
        {
            if (DbUserIsReadOnly())
            {
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, "Trying to save connections but the SQL read only checkbox is checked, aborting!");
                return;
            }

            if (!DatabaseConnector.IsConnected)
                OpenConnection();
            if (DatabaseConnector.GetType() == typeof(MSSqlDatabaseConnector))
            {
                OdbcConnection connection = (OdbcConnection)DatabaseConnector.DbConnection();
                using OdbcTransaction transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable);
                using OdbcCommand selectCommand = new("SELECT * FROM tblCons", connection, transaction);
                using OdbcDataAdapter dataAdapter = new(selectCommand);

                using OdbcCommandBuilder builder = new(dataAdapter)
                {
                    // Avoid optimistic concurrency, check if it is necessary.
                    ConflictOption = ConflictOption.OverwriteChanges,
                    QuotePrefix = "[",
                    QuoteSuffix = "]"
                };

                // Added after the builder, which makes the command for each row in the same event.
                dataAdapter.RowUpdating += (_, e) => SendTextAsUnicode(e.Command);
                dataAdapter.Update(dataTable);
                transaction.Commit();
            }
            else if (DatabaseConnector.GetType() == typeof(MySqlDatabaseConnector))
            {
                MySqlConnection dbConnection = (MySqlConnection) DatabaseConnector.DbConnection();
                using MySqlTransaction transaction = dbConnection.BeginTransaction(System.Data.IsolationLevel.Serializable);
                using MySqlCommand sqlCommand = new();
                sqlCommand.Connection = dbConnection;
                sqlCommand.Transaction = transaction;
                sqlCommand.CommandText = "SELECT * FROM tblCons";
                using MySqlDataAdapter dataAdapter = new(sqlCommand);
                dataAdapter.UpdateBatchSize = 1000;
                using MySqlCommandBuilder cb = new(dataAdapter);
                dataAdapter.Update(dataTable);
                transaction.Commit();
            }
        }

        /// <summary>
        /// The columns are varchar, and .NET sends a varchar parameter as UTF-8, which the driver takes for the code page
        /// of Windows: every letter with an accent would be damaged. As Unicode, the server converts it to the
        /// code page of the column.
        /// </summary>
        private static void SendTextAsUnicode(OdbcCommand command)
        {
            if (command == null)
                return;

            foreach (OdbcParameter parameter in command.Parameters)
            {
                if (parameter.OdbcType is not (OdbcType.VarChar or OdbcType.Char or OdbcType.Text or OdbcType.NVarChar or OdbcType.NText))
                    continue;

                int length = (parameter.Value as string)?.Length ?? 0;
                parameter.OdbcType = length > 4000 ? OdbcType.NText : OdbcType.NVarChar;
                // The whole value, so that the server refuses one that is too long instead of getting it cut off.
                parameter.Size = Math.Max(1, length);
            }
        }

        public void OpenConnection()
        {
            DatabaseConnector.Connect();
        }

        public void CloseConnection()
        {
            DatabaseConnector.Disconnect();
        }

        private bool DbUserIsReadOnly()
        {
            return Properties.OptionsDBsPage.Default.SQLReadOnly;
        }
    }
}