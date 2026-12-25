using System;
using System.Data.Common;
using System.Globalization;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// Lets only one client at a time create or upgrade the tables of a database. The others wait and then look again at what
    /// is there. It is not bound to a transaction, because MySQL ends the transaction with every change of a table.
    /// </summary>
    internal sealed class DatabaseSetupLock : IDisposable
    {
        private const string SqlServerName = "'HuherkoRemote.setup'";
        private const string MySqlName = "CONCAT('HuherkoRemote.setup.', SHA1(DATABASE()))";

        private readonly IDatabaseConnector _connector;

        /// <exception cref="TimeoutException">Another client is still busy.</exception>
        public DatabaseSetupLock(IDatabaseConnector connector)
        {
            _connector = connector;
            TimeSpan timeout = Timeout;
            using DbCommand command = connector.DbCommand(connector is MySqlDatabaseConnector
                ? $"SELECT COALESCE(GET_LOCK({MySqlName}, {(long)timeout.TotalSeconds}), 0)"
                : $"""
                   SET NOCOUNT ON;
                   DECLARE @result int;
                   EXEC @result = sp_getapplock @Resource = {SqlServerName}, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = {(long)timeout.TotalMilliseconds};
                   SELECT CASE WHEN @result >= 0 THEN 1 ELSE 0 END;
                   """);
            command.CommandTimeout = (int)timeout.TotalSeconds + 15;
            if (Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
                throw new TimeoutException(Language.ErrorDatabaseSetupLocked);
        }

        internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

        public void Dispose()
        {
            // The server has released it if the connection is gone.
            if (!_connector.IsConnected) return;

            // The connection goes back to the pool, where it would keep the lock.
            using DbCommand command = _connector.DbCommand(_connector is MySqlDatabaseConnector
                ? $"SELECT RELEASE_LOCK({MySqlName})"
                : $"EXEC sp_releaseapplock @Resource = {SqlServerName}, @LockOwner = 'Session'");
            command.ExecuteNonQuery();
        }
    }
}
