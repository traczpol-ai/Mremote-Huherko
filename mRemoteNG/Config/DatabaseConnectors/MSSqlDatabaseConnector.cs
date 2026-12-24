using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static BrightIdeasSoftware.TreeListView;

// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteNG.Config.DatabaseConnectors
{
    public class MSSqlDatabaseConnector : IDatabaseConnector
    {
        private DbConnection _dbConnection { get; set; } = default!;
        private string _dbConnectionString = "";
        private readonly string _dbHost;
        private readonly string _dbCatalog;
        private readonly string _dbUsername;
        private readonly string _dbPassword;
        private readonly bool _trustServerCertificate;
        private readonly bool _readOnly;

        public DbConnection DbConnection()
        {
            return _dbConnection;
        }

        public DbCommand DbCommand(string dbCommand)
        {
            return new SqlCommand(dbCommand, (SqlConnection) _dbConnection);
        }

        public bool IsConnected => (_dbConnection.State == ConnectionState.Open);

        public MSSqlDatabaseConnector(string sqlServer, string catalog, string username, string password)
            : this(sqlServer, catalog, username, password, false)
        {
        }

        /// <param name="trustServerCertificate">
        /// Accept the server certificate without verifying its chain and name. Off unless the user chose it.
        /// </param>
        /// <param name="readOnly">
        /// Tell the server that the connection only reads, which an availability group may answer from a secondary replica.
        /// </param>
        public MSSqlDatabaseConnector(string sqlServer, string catalog, string username, string password, bool trustServerCertificate, bool readOnly = false)
        {
            _dbHost = sqlServer;
            _dbCatalog = catalog;
            _dbUsername = username;
            _dbPassword = password;
            _trustServerCertificate = trustServerCertificate;
            _readOnly = readOnly;
            Initialize();
        }

        private void Initialize()
        {
            BuildSqlConnectionString();
            _dbConnection = new SqlConnection(_dbConnectionString);
        }

        private void BuildSqlConnectionString()
        {
            if (_dbUsername != "")
                BuildDbConnectionStringWithCustomCredentials();
            else
                BuildDbConnectionStringWithDefaultCredentials();
        }

        private void BuildDbConnectionStringWithCustomCredentials()
        {
            _dbConnectionString = new SqlConnectionStringBuilder
            {
                ApplicationName = "mRemoteNG",
                ApplicationIntent = Intent,
                DataSource = DataSourceWithDefaultPort(_dbHost),
                InitialCatalog = _dbCatalog,
                UserID = _dbUsername,
                Password = _dbPassword,
                IntegratedSecurity = false,
                Encrypt = true,
                TrustServerCertificate = _trustServerCertificate,
                ConnectTimeout = 30,
                MultipleActiveResultSets = true
            }.ToString();
        }

        private void BuildDbConnectionStringWithDefaultCredentials()
        {
            _dbConnectionString = new SqlConnectionStringBuilder
            {
                ApplicationIntent = Intent,
                DataSource = NormalizeDataSource(_dbHost),
                InitialCatalog = _dbCatalog,
                IntegratedSecurity = true,
                TrustServerCertificate = _trustServerCertificate
            }.ToString();
        }

        private ApplicationIntent Intent => _readOnly ? ApplicationIntent.ReadOnly : ApplicationIntent.ReadWrite;

        /// <summary>
        /// SQL Server separates the port with a comma. "server:port" is accepted too; everything else, such as
        /// a named instance, a protocol prefix or an IPv6 address, is passed on as it was typed.
        /// </summary>
        private static string NormalizeDataSource(string server)
        {
            string address = (server ?? string.Empty).Trim();
            Match match = Regex.Match(address, @"^([^:,]+):(\d+)$");
            return match.Success ? $"{match.Groups[1].Value},{match.Groups[2].Value}" : address;
        }

        // A port overrules the name of an instance, so only a plain server name gets the default one.
        private static string DataSourceWithDefaultPort(string server)
        {
            string address = NormalizeDataSource(server);
            return address.Length == 0 || address.IndexOfAny([',', ':', '\\']) >= 0 ? address : address + ",1433";
        }

        public void Connect()
        {
            _dbConnection.Open();
        }

        public async Task ConnectAsync()
        {
            await _dbConnection.OpenAsync();
        }

        public void Disconnect()
        {
            _dbConnection.Close();
        }

        public void AssociateItemToThisConnector(DbCommand dbCommand)
        {
            dbCommand.Connection = (SqlConnection) _dbConnection;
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