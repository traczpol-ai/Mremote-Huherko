using System;
using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using MySql.Data.MySqlClient;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// Keeps every other client from changing the connection list while one reads the stored list and replaces it. All of it
    /// is one transaction, so a save is either complete or did not happen. Without the lock, a list that is read while another
    /// client saves can lack some of its rows, and these would stay in the table beside the new list.
    /// <para>
    /// It locks the table itself, so that it also works against earlier versions of the program, which do not know about it.
    /// No permission beyond those for saving is needed.
    /// </para>
    /// </summary>
    internal sealed class ConnectionListLock : IDisposable
    {
        // The name counts for the whole server, but is limited to 64 characters.
        internal const string MySqlLockName = "CONCAT('HuherkoRemote.', SHA1(DATABASE()))";

        private const int SqlServerLockTimeout = 1222;
        private const int SqlServerDeadlock = 1205;
        private const int MySqlSyntaxError = 1064;
        private const int MySqlLockTimeout = 1205;
        private const int MySqlDeadlock = 1213;
        private const int MySqlLockedByOther = 3572;
        private const int Attempts = 5;
        private const int RetryDelay = 100;

        private readonly IDatabaseConnector _connector;
        private bool _hasNamedLock;

        private ConnectionListLock(IDatabaseConnector connector)
        {
            _connector = connector;
        }

        /// <summary>How long to wait for the save of another client.</summary>
        internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Every command has to use it as long as the lock is held.</summary>
        public DbTransaction Transaction { get; private set; }

        /// <summary>
        /// Runs a save under the lock and commits it. If the server ends the transaction to resolve a deadlock, which it does
        /// to one of the clients that wait for each other, nothing of it is left, and it is done again from the start.
        /// </summary>
        /// <param name="save">Has to read the list again each time.</param>
        /// <exception cref="TimeoutException">Other clients kept the list locked for too long. Nothing was changed.</exception>
        public static void Run(IDatabaseConnector connector, Action<DbTransaction> save)
        {
            Stopwatch watch = Stopwatch.StartNew();
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    using ConnectionListLock listLock = Acquire(connector, Timeout - watch.Elapsed);
                    save(listLock.Transaction);
                    listLock.Transaction.Commit();
                    return;
                }
                catch (DbException ex) when (IsLockTimeout(ex) || (IsDeadlock(ex) && (attempt == Attempts || watch.Elapsed >= Timeout)))
                {
                    throw new TimeoutException(Language.ErrorConnectionListLocked, ex);
                }
                catch (DbException ex) when (IsDeadlock(ex))
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Saving the connection list again after a deadlock in the database: {ex.Message}", true);
                }

                // Not the same for all, so that two clients do not meet again.
                Thread.Sleep(Random.Shared.Next(RetryDelay, 3 * RetryDelay));
            }
        }

        /// <summary>Reads again if the server ended the command because it and the save of another client waited for each other.</summary>
        internal static T RetryAfterDeadlock<T>(Func<T> read)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return read();
                }
                catch (DbException ex) when (IsDeadlock(ex) && attempt < Attempts)
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Reading the connection list again after a deadlock in the database: {ex.Message}", true);
                }

                Thread.Sleep(Random.Shared.Next(RetryDelay, 3 * RetryDelay));
            }
        }

        internal static ConnectionListLock Acquire(IDatabaseConnector connector, TimeSpan timeout)
        {
            ConnectionListLock result = new(connector);
            try
            {
                if (timeout < TimeSpan.FromSeconds(1)) timeout = TimeSpan.FromSeconds(1);
                if (connector is MySqlDatabaseConnector)
                    result.LockMySql(timeout);
                else
                    result.LockSqlServer(timeout);
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        /// <summary>Takes back what was not committed.</summary>
        public void Dispose()
        {
            Transaction?.Dispose();
            if (!_hasNamedLock || !_connector.IsConnected) return;

            // The connection goes back to the pool, where it would keep the lock.
            _hasNamedLock = false;
            using DbCommand release = _connector.DbCommand($"SELECT RELEASE_LOCK({MySqlLockName})");
            release.ExecuteScalar();
        }

        private void LockSqlServer(TimeSpan timeout)
        {
            Transaction = _connector.DbConnection().BeginTransaction(IsolationLevel.Serializable);
            Execute($"SET LOCK_TIMEOUT {(long)timeout.TotalMilliseconds}", timeout);
            try
            {
                Execute("SELECT COUNT(*) FROM tblCons WITH (TABLOCKX, HOLDLOCK)", timeout);
            }
            finally
            {
                if (_connector.IsConnected) Execute("SET LOCK_TIMEOUT -1", timeout);
            }
        }

        private void LockMySql(TimeSpan timeout)
        {
            Stopwatch watch = Stopwatch.StartNew();
            // LOCK TABLES would need a permission of its own. This lock lets the clients that know it wait in a queue.
            string seconds = ((long)timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            if (Convert.ToInt64(Execute($"SELECT COALESCE(GET_LOCK({MySqlLockName}, {seconds}), 0)", timeout), CultureInfo.InvariantCulture) != 1)
                throw new TimeoutException(Language.ErrorConnectionListLocked);
            _hasNamedLock = true;

            // The upgrades of the tables leave SQL_SAFE_UPDATES turned on, which forbids to delete all rows of a table.
            Execute("SET SESSION innodb_lock_wait_timeout = 20, SESSION sql_safe_updates = 0", timeout);

            // InnoDB locks row by row. If it waited in the middle of the table, it would keep the rows before from the other
            // client, which would end in a deadlock, and it would not go back for rows that were added before that place. So
            // either all rows are free, or none is kept. The column has no index, so that the rows themselves are read.
            const string lockAllRows = "SELECT MAX(LastChange) FROM tblCons FOR UPDATE";
            string noWait = " NOWAIT";
            while (true)
            {
                Transaction = _connector.DbConnection().BeginTransaction(IsolationLevel.Serializable);
                try
                {
                    Execute(lockAllRows + noWait, timeout);
                    // Before MySQL 8, the statement may have waited: rows that were added meanwhile are locked now.
                    if (noWait.Length == 0) Execute(lockAllRows, timeout);
                    return;
                }
                catch (MySqlException ex) when (ex.Number == MySqlSyntaxError && noWait.Length > 0)
                {
                    noWait = "";
                    Execute("SET SESSION innodb_lock_wait_timeout = 1", timeout);
                }
                catch (MySqlException ex) when (ex.Number is MySqlLockedByOther or MySqlLockTimeout or MySqlDeadlock && watch.Elapsed < timeout)
                {
                    Thread.Sleep(RetryDelay);
                }

                Transaction.Dispose();
                Transaction = null;
            }
        }

        private object Execute(string sql, TimeSpan timeout)
        {
            using DbCommand command = _connector.DbCommand(sql);
            command.Transaction = Transaction;
            // The server gives up first, with an error that names the reason.
            command.CommandTimeout = (int)timeout.TotalSeconds + 15;
            return command.ExecuteScalar();
        }

        private static bool IsLockTimeout(DbException exception) => exception switch
        {
            OdbcException odbc => HasError(odbc, SqlServerLockTimeout),
            MySqlException mySql => mySql.Number is MySqlLockTimeout or MySqlLockedByOther,
            _ => false
        };

        private static bool IsDeadlock(DbException exception) => exception switch
        {
            OdbcException odbc => HasError(odbc, SqlServerDeadlock),
            MySqlException mySql => mySql.Number == MySqlDeadlock,
            _ => false
        };

        private static bool HasError(OdbcException exception, int number) =>
            exception.Errors.Cast<OdbcError>().Any(error => error.NativeError == number);
    }
}
