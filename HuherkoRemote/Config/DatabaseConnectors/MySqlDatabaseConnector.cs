using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Authentication;
using System.Threading.Tasks;
using HuherkoRemote.Resources.Language;
using MySql.Data.MySqlClient;

// ReSharper disable ArrangeAccessorOwnerBody

namespace HuherkoRemote.Config.DatabaseConnectors
{
    public class MySqlDatabaseConnector : IDatabaseConnector
    {
        private DbConnection _dbConnection { get; set; } = default(MySqlConnection);
        private string _dbConnectionString = "";
        private readonly string _dbHost;
        private readonly string _dbPort;
        private readonly string _dbName;
        private readonly string _dbUsername;
        private readonly string _dbPassword;
        private readonly bool _trustServerCertificate;
        private readonly DatabaseConnectionOptions _options;

        public DbConnection DbConnection()
        {
            return _dbConnection;
        }

        public DbCommand DbCommand(string dbCommand)
        {
            return new MySqlCommand(dbCommand, (MySqlConnection) _dbConnection);
        }

        public bool IsConnected => (_dbConnection.State == ConnectionState.Open);

        /// <param name="trustServerCertificate">
        /// Accept the server without verifying its certificate, as earlier versions always did. The connection is then only
        /// encrypted if the server offers that. Off unless the user chose it.
        /// </param>
        /// <param name="options">The advanced options, if the user set any.</param>
        public MySqlDatabaseConnector(string host, string database, string username, string password, bool trustServerCertificate = false, DatabaseConnectionOptions options = null)
        {
            _options = options ?? new DatabaseConnectionOptions();
            if (_options.Problem(true, host) is { } problem)
                throw new DatabaseOptionException(problem);
            // TODO: add custom port handling?
            string[] hostParts = host.Split(new char[]{':'}, 2);
            _dbHost = hostParts[0];
            _dbPort = (hostParts.Length == 2)?hostParts[1]:"3306";
            _dbName = database;
            _dbUsername = username;
            _dbPassword = password;
            _trustServerCertificate = trustServerCertificate;
            Initialize();
        }

        private void Initialize()
        {
            BuildSqlConnectionString();
            _dbConnection = new MySqlConnection(_dbConnectionString);
        }

        private void BuildSqlConnectionString()
        {
            // The builder quotes the values, so that a character such as ";" in one of them cannot set other options.
            MySqlConnectionStringBuilder builder = new()
            {
                Server = _dbHost ?? "",
                Port = uint.Parse(_dbPort, CultureInfo.InvariantCulture),
                Database = _dbName ?? "",
                UserID = _dbUsername ?? "",
                Password = _dbPassword ?? "",
                SslMode = SslMode()
            };
            if (_options.ConnectTimeout > 0)
                builder.ConnectionTimeout = (uint)_options.ConnectTimeout;
            if (_options.CommandTimeout > 0)
                builder.DefaultCommandTimeout = (uint)_options.CommandTimeout;
            if (_options.NetworkProtocol != DatabaseNetworkProtocol.Default)
                builder.ConnectionProtocol = _options.NetworkProtocol switch
                {
                    DatabaseNetworkProtocol.NamedPipes => MySqlConnectionProtocol.NamedPipe,
                    DatabaseNetworkProtocol.SharedMemory => MySqlConnectionProtocol.SharedMemory,
                    _ => MySqlConnectionProtocol.Tcp
                };
            _dbConnectionString = builder.ConnectionString;
        }

        private MySqlSslMode SslMode()
        {
            // Never leaves this computer, and MySQL has no encryption for it.
            if (_options.NetworkProtocol == DatabaseNetworkProtocol.SharedMemory) return MySqlSslMode.Disabled;
            return _options.Encryption switch
            {
                DatabaseEncryption.Optional => MySqlSslMode.Preferred,
                DatabaseEncryption.Strict => MySqlSslMode.VerifyFull,
                DatabaseEncryption.Mandatory => _trustServerCertificate ? MySqlSslMode.Required : MySqlSslMode.VerifyFull,
                _ => _trustServerCertificate ? MySqlSslMode.Preferred : MySqlSslMode.VerifyFull
            };
        }
        
        public void Connect()
        {
            try
            {
                _dbConnection.Open();
            }
            catch (MySqlException ex) when (DatabaseConnectionTester.IsCertificateFailure(ex))
            {
                throw new AuthenticationException(Language.ServerCertificateNotTrusted, ex);
            }
        }

        public async Task ConnectAsync()
        {
            try
            {
                await _dbConnection.OpenAsync();
            }
            catch (MySqlException ex) when (DatabaseConnectionTester.IsCertificateFailure(ex))
            {
                throw new AuthenticationException(Language.ServerCertificateNotTrusted, ex);
            }
        }

        public void Disconnect()
        {
            _dbConnection.Close();
        }

        public void AssociateItemToThisConnector(DbCommand dbCommand)
        {
            dbCommand.Connection = (MySqlConnection) _dbConnection;
        }

        public void Dispose()
        {
            Dispose(true);
        }
        private void Dispose(bool itIsSafeToFreeManagedObjects)
        {
            if (!itIsSafeToFreeManagedObjects) return;
            _dbConnection.Close();
            _dbConnection.Dispose();
        }
    }
}