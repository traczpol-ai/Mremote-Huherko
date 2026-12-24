using System;
using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// ReSharper disable ArrangeAccessorOwnerBody

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// Connects to Microsoft SQL Server through the ODBC driver of Microsoft, see <see cref="SqlServerOdbcDriver"/>.
    /// ODBC only knows parameters by their position: use
    /// <see cref="DatabaseConnectorExtensions.ParameterizedCommand"/> for a command with parameters.
    /// </summary>
    public class MSSqlDatabaseConnector : IDatabaseConnector
    {
        private readonly OdbcConnection _dbConnection;
        private readonly string _dbHost;
        private readonly string _dbCatalog;
        private readonly string _dbUsername;
        private readonly string _dbPassword;
        private readonly bool _trustServerCertificate;
        private readonly bool _readOnly;
        private string? _driver;

        public DbConnection DbConnection()
        {
            return _dbConnection;
        }

        public DbCommand DbCommand(string dbCommand)
        {
            return new OdbcCommand(dbCommand, _dbConnection);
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

            // A missing driver is reported when the connection is opened, not when the connector is created.
            _driver = SqlServerOdbcDriver.Find();
            _dbConnection = new OdbcConnection(BuildConnectionString(_driver ?? SqlServerOdbcDriver.Names[0]))
            {
                ConnectionTimeout = UsesWindowsAuthentication ? 15 : 30
            };
        }

        // An empty user name is Windows authentication
        private bool UsesWindowsAuthentication => string.IsNullOrEmpty(_dbUsername);

        // LocalDB runs on this computer for this user only and offers no encryption; the driver fails if it is asked for.
        private bool IsLocalDb => NormalizeDataSource(_dbHost).StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase);

        private string BuildConnectionString(string driver)
        {
            // The driver takes the first of two equal keywords, so the ones that protect the connection come first.
            StringBuilder connectionString = new();
            Append(connectionString, "Driver", Quote(driver));
            Append(connectionString, "Encrypt", IsLocalDb ? "no" : "yes");
            Append(connectionString, "TrustServerCertificate", _trustServerCertificate ? "yes" : "no");
            Append(connectionString, "ApplicationIntent", _readOnly ? "ReadOnly" : "ReadWrite");
            Append(connectionString, "MARS_Connection", "yes");
            Append(connectionString, "APP", "Huherko Remote");
            Append(connectionString, "Server", Quote(UsesWindowsAuthentication ? NormalizeDataSource(_dbHost) : DataSourceWithDefaultPort(_dbHost)));
            Append(connectionString, "Database", Quote(_dbCatalog));
            if (UsesWindowsAuthentication)
            {
                Append(connectionString, "Trusted_Connection", "yes");
            }
            else
            {
                Append(connectionString, "UID", Quote(_dbUsername));
                Append(connectionString, "PWD", Quote(_dbPassword));
            }

            return connectionString.ToString();
        }

        private static void Append(StringBuilder connectionString, string keyword, string value)
        {
            // Without the keyword the server chooses, as with an empty value before: the default database of the login.
            if (value.Length > 0)
                connectionString.Append(keyword).Append('=').Append(value).Append(';');
        }

        /// <summary>
        /// Puts a value in braces, which keeps every character in it from ending the value or starting a keyword.
        /// OdbcConnectionStringBuilder is not used, because it takes a value such as "{abc}" for one that is already
        /// in braces, and the password would lose them.
        /// </summary>
        private static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            // The driver would stop reading at this character and miss everything behind it.
            if (value.Contains('\0'))
                throw new ArgumentException("The SQL Server settings contain a null character.");

            return "{" + value.Replace("}", "}}") + "}";
        }

        /// <summary>
        /// SQL Server separates the port with a comma. "server:port" is accepted too, and an IPv6 address in brackets,
        /// which the driver does not know; everything else, such as a named instance, a protocol prefix or a plain
        /// IPv6 address, is passed on as it was typed.
        /// </summary>
        private static string NormalizeDataSource(string server)
        {
            string address = (server ?? string.Empty).Trim();
            Match match = Regex.Match(address, @"^([^:,]+):(\d+)$");
            if (match.Success)
                return $"{match.Groups[1].Value},{match.Groups[2].Value}";

            match = Regex.Match(address, @"^(tcp:)?\[([0-9A-Fa-f:.%]+)\](?:[:,](\d+))?$");
            if (!match.Success)
                return address;
            return match.Groups[1].Value + match.Groups[2].Value + (match.Groups[3].Success ? "," + match.Groups[3].Value : "");
        }

        // A port overrules the name of an instance, so only a plain server name gets the default one.
        private static string DataSourceWithDefaultPort(string server)
        {
            string address = NormalizeDataSource(server);
            return address.Length == 0 || address.IndexOfAny([',', ':', '\\']) >= 0 ? address : address + ",1433";
        }

        public void Connect()
        {
            UseInstalledDriver();

            try
            {
                _dbConnection.Open();
            }
            catch (OdbcException ex) when (ex.Errors.Cast<OdbcError>().Any(error => error.SQLState is "IM002" or "IM003"))
            {
                // Registered, but its files are gone or cannot be loaded
                throw new SqlServerOdbcDriverMissingException(ex);
            }
        }

        // The driver may have been installed, or replaced by a newer one, since the connector was created.
        private void UseInstalledDriver()
        {
            if (_dbConnection.State != ConnectionState.Closed)
                return;

            string driver = SqlServerOdbcDriver.Find() ?? throw new SqlServerOdbcDriverMissingException();
            if (driver == _driver)
                return;

            _dbConnection.ConnectionString = BuildConnectionString(driver);
            _driver = driver;
        }

        // OdbcConnection.OpenAsync opens on the calling thread, which would block the window of the options.
        public Task ConnectAsync() => Task.Run(Connect);

        public void Disconnect()
        {
            _dbConnection.Close();
        }

        public void AssociateItemToThisConnector(DbCommand dbCommand)
        {
            dbCommand.Connection = _dbConnection;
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
