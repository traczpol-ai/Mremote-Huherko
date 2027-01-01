using System;
using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Threading;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Messages;
using HuherkoRemote.App;
using MySql.Data.MySqlClient;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.DataProviders
{
    [SupportedOSPlatform("windows")]
    public class SqlDataProvider(IDatabaseConnector databaseConnector) : IDataProvider<DataTable>
    {
        public IDatabaseConnector DatabaseConnector { get; } = databaseConnector;

        public DataTable Load() => Load(null);

        /// <param name="transaction">The transaction of a <see cref="ConnectionListLock"/>, or null to only read.</param>
        internal DataTable Load(DbTransaction transaction)
        {
            if (DatabaseConnector is MSSqlDatabaseConnector)
                return transaction == null ? ConnectionListLock.RetryAfterDeadlock(() => LoadFromSqlServer(null)) : LoadFromSqlServer(transaction);

            DataTable dataTable = new();
            // For a save, not the rows as they were when the transaction began, but as they are now.
            DbCommand dbQuery = DatabaseConnector.DbCommand("SELECT * FROM tblCons ORDER BY PositionID ASC" + (transaction == null ? "" : " FOR UPDATE"));
            DatabaseConnector.AssociateItemToThisConnector(dbQuery);
            dbQuery.Transaction = transaction;
            if (!DatabaseConnector.IsConnected)
                OpenConnection();
            DbDataReader dbDataReader = dbQuery.ExecuteReader(transaction == null ? CommandBehavior.CloseConnection : CommandBehavior.Default);

            if (dbDataReader.HasRows)
                dataTable.Load(dbDataReader);
            dbDataReader.Close();

            // A new row needs a value here before the server gives it the real one. Negative ones are never in the database.
            if (dataTable.Columns["ID"] is { } id)
            {
                id.AutoIncrementSeed = -1;
                id.AutoIncrementStep = -1;
                id.AutoIncrement = true;
            }

            return dataTable;
        }

        /// <summary>The list and the row of tblRoot that belongs to it, also while another client saves. Needs no more than the permission to read.</summary>
        internal (DataTable Rows, SqlConnectionListMetaData MetaData) LoadWithMetaData()
        {
            if (!DatabaseConnector.IsConnected) OpenConnection();
            const int attempts = 5;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return ConnectionListLock.RetryAfterDeadlock(ReadBoth);
                }
                // Another client has just added columns.
                catch (MySqlException ex) when (ex.Number == MySqlTableChanged && attempt < attempts)
                {
                    Thread.Sleep(100);
                }
            }
        }

        private const int MySqlTableChanged = 1412;

        private (DataTable, SqlConnectionListMetaData) ReadBoth()
        {
            if (DatabaseConnector is MSSqlDatabaseConnector)
            {
                // A save locks tblCons first and writes tblRoot last. As long as we hold tblCons, both stay as they are.
                using DbTransaction transaction = DatabaseConnector.DbConnection().BeginTransaction(System.Data.IsolationLevel.ReadCommitted);
                DataTable rows = LoadFromSqlServer((OdbcTransaction)transaction, "TABLOCK, HOLDLOCK");
                return (rows, SqlDatabaseMetaDataRetriever.ReadMetaData(DatabaseConnector, transaction));
            }

            // In InnoDB, everything in the transaction is read as it was at the first command.
            using DbTransaction snapshot = DatabaseConnector.DbConnection().BeginTransaction(System.Data.IsolationLevel.RepeatableRead);
            DataTable table = new();
            using (DbCommand command = DatabaseConnector.DbCommand("SELECT * FROM tblCons ORDER BY PositionID ASC"))
            {
                command.Transaction = snapshot;
                using DbDataReader reader = command.ExecuteReader();
                if (reader.HasRows) table.Load(reader);
            }

            return (table, SqlDatabaseMetaDataRetriever.ReadMetaData(DatabaseConnector, snapshot));
        }

        private DataTable LoadFromSqlServer(DbTransaction transaction, string hints = "TABLOCK")
        {
            if (!DatabaseConnector.IsConnected)
                OpenConnection();

            DataTable dataTable = new();
            // Without the lock of the table, rows are missing if another client saves while they are read.
            using OdbcCommand selectCommand = (OdbcCommand)DatabaseConnector.DbCommand($"SELECT * FROM tblCons WITH ({hints}) ORDER BY PositionID ASC");
            selectCommand.Transaction = (OdbcTransaction)transaction;
            using OdbcDataAdapter dataAdapter = new(selectCommand);
            dataAdapter.FillSchema(dataTable, SchemaType.Source);

            // The driver reports varchar(max) with the length 0, which would allow no text at all in it.
            foreach (DataColumn column in dataTable.Columns)
                if (column.DataType == typeof(string) && column.MaxLength == 0)
                    column.MaxLength = -1;

            dataAdapter.Fill(dataTable);

            // Without a row the serializer makes the columns itself, as for a table that does not exist.
            return dataTable.Rows.Count > 0 ? dataTable : new DataTable();
        }

        public void Save(DataTable dataTable) => Save(dataTable, null);

        /// <param name="transaction">The transaction of a <see cref="ConnectionListLock"/>, which commits it, or null for one of its own.</param>
        internal void Save(DataTable dataTable, DbTransaction transaction)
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
                using OdbcTransaction ownTransaction = transaction == null ? connection.BeginTransaction(System.Data.IsolationLevel.Serializable) : null;
                using OdbcCommand selectCommand = new("SELECT * FROM tblCons", connection, (OdbcTransaction)transaction ?? ownTransaction);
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
                ownTransaction?.Commit();
            }
            else if (DatabaseConnector.GetType() == typeof(MySqlDatabaseConnector))
            {
                MySqlConnection dbConnection = (MySqlConnection) DatabaseConnector.DbConnection();
                using MySqlTransaction ownTransaction = transaction == null ? dbConnection.BeginTransaction(System.Data.IsolationLevel.Serializable) : null;
                using MySqlCommand sqlCommand = new();
                sqlCommand.Connection = dbConnection;
                sqlCommand.Transaction = (MySqlTransaction)transaction ?? ownTransaction;
                sqlCommand.CommandText = "SELECT * FROM tblCons";
                using MySqlDataAdapter dataAdapter = new(sqlCommand);
                dataAdapter.UpdateBatchSize = 1000;
                using MySqlCommandBuilder cb = new(dataAdapter);
                dataAdapter.Update(dataTable);
                ownTransaction?.Commit();
            }
        }

        /// <summary>
        /// The columns are varchar, and .NET sends a varchar parameter as UTF-8, which the driver takes for the code page
        /// of Windows: every letter with an accent would be damaged. As Unicode, the server converts it to the
        /// code page of the column. Plain ASCII stays varchar, because it is the same in all of them and the server cannot
        /// always use the primary key to look for a Unicode value.
        /// </summary>
        internal static void SendTextAsUnicode(OdbcCommand command)
        {
            if (command == null)
                return;

            foreach (OdbcParameter parameter in command.Parameters)
            {
                if (parameter.OdbcType is not (OdbcType.VarChar or OdbcType.Char or OdbcType.Text or OdbcType.NVarChar or OdbcType.NText))
                    continue;

                string text = parameter.Value as string ?? string.Empty;
                int length = text.Length;
                parameter.OdbcType = length > 4000 ? OdbcType.NText
                    : System.Text.Ascii.IsValid(text) ? OdbcType.VarChar
                    : OdbcType.NVarChar;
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