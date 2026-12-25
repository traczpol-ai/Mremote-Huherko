using HuherkoRemote.Security;
using System;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    [SupportedOSPlatform("windows")]
    public static class DatabaseConnectorFactory
    {
        public static IDatabaseConnector DatabaseConnectorFromSettings()
        {
            // TODO: add custom port handling?
            string sqlType = Properties.OptionsDBsPage.Default.SQLServerType;
            string sqlHost = Properties.OptionsDBsPage.Default.SQLHost;
            string sqlCatalog = Properties.OptionsDBsPage.Default.SQLDatabaseName;
            string sqlUsername = Properties.OptionsDBsPage.Default.SQLUser;
            string sqlPassword = OptionPasswords.Unprotect(Properties.OptionsDBsPage.Default.SQLPass);
            bool trustServerCertificate = Properties.OptionsDBsPage.Default.SQLTrustServerCertificate;

            bool readOnly = Properties.OptionsDBsPage.Default.SQLReadOnly;

            return DatabaseConnector(sqlType, sqlHost, sqlCatalog, sqlUsername, sqlPassword, trustServerCertificate, readOnly);
        }

        public static IDatabaseConnector DatabaseConnector(string type, string server, string database, string username, string password, bool trustServerCertificate, bool readOnly = false)
        {
            return type switch
            {
                "mysql" => new MySqlDatabaseConnector(server, database, username, password, trustServerCertificate),
                "odbc" => throw new NotSupportedException("ODBC database connections are not supported for schema initialization. Please use a supported database backend."),
                "mssql" => new MSSqlDatabaseConnector(server, database, username, password, trustServerCertificate, readOnly),
                _ => new MSSqlDatabaseConnector(server, database, username, password, trustServerCertificate, readOnly)
            };
        }
    }
}