using System;
using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Globalization;
using System.Linq;
using HuherkoRemote.Resources.Language;
using MySql.Data.MySqlClient;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// Keeps every other client from changing the connection list while one reads the stored list and replaces it. All of it
    /// is one transaction, so a save is either complete or did not happen. Without the lock, a list that is read while another
    /// client saves can lack some of its rows, and these would stay in the table beside the new list.
    /// <para>
    /// It locks the table itself, so that it also works against clients that do not know about it: earlier versions and
    /// mRemoteNG. No permission beyond those for saving is needed.
    /// </para>
    /// </summary>
    internal sealed class ConnectionListLock : IDisposable
    {
        private const int SqlServerLockTimeout = 1222;
        private const int MySqlLockWaitTimeout = 1205;

        // The name counts for the whole server, but is limited to 64 characters.
        private const string MySqlLockName = "CONCAT('HuherkoRemote.', SHA1(DATABASE()))";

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

        /// <exception cref="TimeoutException">Another client kept the list locked for too long. Nothing was changed.</exception>
        public static ConnectionListLock Acquire(IDatabaseConnector connector)
        {
            ConnectionListLock result = new(connector);
            try
            {
                if (connector is MySqlDatabaseConnector)
                    result.LockMySql();
                else
                    result.LockSqlServer();
                return result;
            }
            catch (DbException ex) when (IsLockTimeout(ex))
            {
                result.Dispose();
                throw new TimeoutException(Language.ErrorConnectionListLocked, ex);
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        public void Commit() => Transaction.Commit();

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

        private void LockSqlServer()
        {
            Transaction = _connector.DbConnection().BeginTransaction(IsolationLevel.Serializable);
            Execute($"SET LOCK_TIMEOUT {(long)Timeout.TotalMilliseconds}");
            try
            {
                Execute("SELECT COUNT(*) FROM tblCons WITH (TABLOCKX, HOLDLOCK)");
            }
            finally
            {
                if (_connector.IsConnected) Execute("SET LOCK_TIMEOUT -1");
            }
        }

        private void LockMySql()
        {
            // LOCK TABLES would need a permission of its own. This lock keeps the clients that know it from a deadlock.
            string seconds = Math.Max(1, (long)Timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            if (!Equals(Convert.ToInt64(Execute($"SELECT COALESCE(GET_LOCK({MySqlLockName}, {seconds}), 0)"), CultureInfo.InvariantCulture), 1L))
                throw new TimeoutException(Language.ErrorConnectionListLocked);
            _hasNamedLock = true;

            // The upgrades of the tables leave SQL_SAFE_UPDATES turned on, which forbids to delete all rows of a table.
            Execute($"SET SESSION innodb_lock_wait_timeout = {seconds}, SESSION sql_safe_updates = 0");
            Transaction = _connector.DbConnection().BeginTransaction(IsolationLevel.Serializable);
            // InnoDB locks row by row and does not go back for rows that were added before the one it waited for. So this only
            // waits for the save of another client, and the list is read afterwards.
            Execute("SELECT COUNT(*) FROM tblCons FOR UPDATE");
        }

        private object Execute(string sql)
        {
            using DbCommand command = _connector.DbCommand(sql);
            command.Transaction = Transaction;
            // The server gives up first, with an error that names the reason.
            command.CommandTimeout = (int)Timeout.TotalSeconds + 15;
            return command.ExecuteScalar();
        }

        private static bool IsLockTimeout(DbException exception) => exception switch
        {
            OdbcException odbc => odbc.Errors.Cast<OdbcError>().Any(error => error.NativeError == SqlServerLockTimeout),
            MySqlException mySql => mySql.Number == MySqlLockWaitTimeout,
            _ => false
        };
    }
}
