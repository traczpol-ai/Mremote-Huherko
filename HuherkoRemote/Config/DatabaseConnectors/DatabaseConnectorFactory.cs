using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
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

            return DatabaseConnector(sqlType, sqlHost, sqlCatalog, sqlUsername, sqlPassword, trustServerCertificate, readOnly, WarnIfNotProtected(DatabaseConnectionOptions.FromSettings()));
        }

        private static bool _warned;

        // The user confirms it on the options page, but the settings can also come from a file or from an administrator.
        private static DatabaseConnectionOptions WarnIfNotProtected(DatabaseConnectionOptions options)
        {
            if (options.Encryption == DatabaseEncryption.Optional && !_warned)
            {
                _warned = true;
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.SqlEncryptionOptionalWarning);
            }

            return options;
        }

        public static IDatabaseConnector DatabaseConnector(string type, string server, string database, string username, string password, bool trustServerCertificate, bool readOnly = false, DatabaseConnectionOptions options = null)
        {
            return type switch
            {
                "mysql" => new MySqlDatabaseConnector(server, database, username, password, trustServerCertificate, options),
                "odbc" => throw new NotSupportedException("ODBC database connections are not supported for schema initialization. Please use a supported database backend."),
                "mssql" => new MSSqlDatabaseConnector(server, database, username, password, trustServerCertificate, readOnly, options),
                _ => new MSSqlDatabaseConnector(server, database, username, password, trustServerCertificate, readOnly, options)
            };
        }
    }
}