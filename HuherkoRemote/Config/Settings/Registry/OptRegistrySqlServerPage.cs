using System;
using System.Runtime.Versioning;
using Microsoft.Win32;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Security;
using HuherkoRemote.Tools.WindowsRegistry;

namespace HuherkoRemote.Config.Settings.Registry
{
    [SupportedOSPlatform("windows")]
    public sealed partial class OptRegistrySqlServerPage
    {
        /// <summary>
        /// Specifies whether SQL Server is being used.
        /// </summary>
        public WinRegistryEntry<bool> UseSQLServer { get; private set; }

        /// <summary>
        /// Specifies the type of SQL Server being used.
        /// </summary>
        public WinRegistryEntry<string> SQLServerType { get; private set; }

        /// <summary>
        /// Specifies the host of the SQL Server.
        /// </summary>
        public WinRegistryEntry<string> SQLHost { get; private set; }

        /// <summary>
        /// Specifies the name/instance of the SQL database.
        /// </summary>
        public WinRegistryEntry<string> SQLDatabaseName { get; private set; }

        /// <summary>
        /// Specifies the username for accessing the SQL Server.
        /// </summary>
        public WinRegistryEntry<string> SQLUser { get; private set; }

        /// <summary>
        /// Specifies the password for accessing the SQL Server.
        /// </summary>
        public WinRegistryEntry<string> SQLPassword { get; private set; }

        /// <summary>
        /// Specifies whether the SQL connection is read-only.
        /// </summary>
        public WinRegistryEntry<bool> SQLReadOnly { get; private set; }

        /// <summary>
        /// Specifies whether the SQL Server certificate is accepted without verifying its chain and name.
        /// </summary>
        public WinRegistryEntry<bool> SQLTrustServerCertificate { get; private set; }

        /// <summary>
        /// Specifies the seconds to wait for a connection, 0 for the usual ones.
        /// </summary>
        public WinRegistryEntry<int> SQLConnectTimeout { get; private set; }

        /// <summary>
        /// Specifies the seconds to wait for the answer to a command, 0 for the usual ones.
        /// </summary>
        public WinRegistryEntry<int> SQLCommandTimeout { get; private set; }

        /// <summary>
        /// Specifies the size of the network packets in bytes, 0 for the usual one.
        /// </summary>
        public WinRegistryEntry<int> SQLPacketSize { get; private set; }

        /// <summary>
        /// Specifies the network protocol.
        /// </summary>
        public WinRegistryEntry<string> SQLNetworkProtocol { get; private set; }

        /// <summary>
        /// Specifies how the connection is encrypted.
        /// </summary>
        public WinRegistryEntry<string> SQLEncryption { get; private set; }

        /// <summary>
        /// Specifies the name that the certificate of the server has to contain, if it is not the name of the server.
        /// </summary>
        public WinRegistryEntry<string> SQLHostNameInCertificate { get; private set; }

        /// <summary>
        /// Specifies whether several results can be open on one connection (MARS).
        /// </summary>
        public WinRegistryEntry<bool> SQLMultipleActiveResultSets { get; private set; }

        /// <summary>
        /// Specifies whether columns that are encrypted with Always Encrypted are decrypted on this computer.
        /// </summary>
        public WinRegistryEntry<bool> SQLAlwaysEncrypted { get; private set; }

        /// <summary>
        /// Specifies whether Always Encrypted uses a secure enclave of the server.
        /// </summary>
        public WinRegistryEntry<bool> SQLSecureEnclaves { get; private set; }

        /// <summary>
        /// Specifies how the enclave is attested.
        /// </summary>
        public WinRegistryEntry<string> SQLAttestationProtocol { get; private set; }

        /// <summary>
        /// Specifies the address of the attestation service.
        /// </summary>
        public WinRegistryEntry<string> SQLAttestationUrl { get; private set; }

        /// <summary>
        /// Specifies how the user signs in.
        /// </summary>
        public WinRegistryEntry<string> SQLAuthentication { get; private set; }

        public OptRegistrySqlServerPage() : this(WindowsRegistryInfo.Hive, WindowsRegistryInfo.SQLServerOptions)
        {
        }

        /// <summary>
        /// Reads from an explicit location, so that tests can use a throwaway
        /// <see cref="RegistryHive.CurrentUser"/> path.
        /// </summary>
        internal OptRegistrySqlServerPage(RegistryHive hive, string subKey)
        {
            UseSQLServer = new WinRegistryEntry<bool>(hive, subKey, nameof(UseSQLServer)).ReadPolicy();
            SQLServerType = new WinRegistryEntry<string>(hive, subKey, nameof(SQLServerType)).ReadPolicy();
            SQLHost = new WinRegistryEntry<string>(hive, subKey, nameof(SQLHost)).ReadPolicy();
            SQLDatabaseName = new WinRegistryEntry<string>(hive, subKey, nameof(SQLDatabaseName)).ReadPolicy();
            SQLUser = new WinRegistryEntry<string>(hive, subKey, nameof(SQLUser)).ReadPolicy();
            SQLPassword = new WinRegistryEntry<string>(hive, subKey, nameof(SQLPassword)).ReadPolicy();
            SQLReadOnly = new WinRegistryEntry<bool>(hive, subKey, nameof(SQLReadOnly)).ReadPolicy();
            SQLTrustServerCertificate = new WinRegistryEntry<bool>(hive, subKey, nameof(SQLTrustServerCertificate)).ReadPolicy();
            SQLConnectTimeout = new WinRegistryEntry<int>(hive, subKey, nameof(SQLConnectTimeout)).ReadPolicy();
            SQLCommandTimeout = new WinRegistryEntry<int>(hive, subKey, nameof(SQLCommandTimeout)).ReadPolicy();
            SQLPacketSize = new WinRegistryEntry<int>(hive, subKey, nameof(SQLPacketSize)).ReadPolicy();
            SQLNetworkProtocol = new WinRegistryEntry<string>(hive, subKey, nameof(SQLNetworkProtocol)).ReadPolicy();
            SQLEncryption = new WinRegistryEntry<string>(hive, subKey, nameof(SQLEncryption)).ReadPolicy();
            SQLHostNameInCertificate = new WinRegistryEntry<string>(hive, subKey, nameof(SQLHostNameInCertificate)).ReadPolicy();
            SQLMultipleActiveResultSets = new WinRegistryEntry<bool>(hive, subKey, nameof(SQLMultipleActiveResultSets)).ReadPolicy();
            SQLAlwaysEncrypted = new WinRegistryEntry<bool>(hive, subKey, nameof(SQLAlwaysEncrypted)).ReadPolicy();
            SQLSecureEnclaves = new WinRegistryEntry<bool>(hive, subKey, nameof(SQLSecureEnclaves)).ReadPolicy();
            SQLAttestationProtocol = new WinRegistryEntry<string>(hive, subKey, nameof(SQLAttestationProtocol)).ReadPolicy();
            SQLAttestationUrl = new WinRegistryEntry<string>(hive, subKey, nameof(SQLAttestationUrl)).ReadPolicy();
            SQLAuthentication = new WinRegistryEntry<string>(hive, subKey, nameof(SQLAuthentication)).ReadPolicy();

            SetupValidation();
            Apply();
        }

        /// <summary>
        /// Configures validation settings for various parameters
        /// </summary>
        private void SetupValidation()
        {
            SQLServerType.SetValidation(
                new string[] {
                    "mssql",
                    "mysql"
                });
            SQLNetworkProtocol.SetValidation(Enum.GetNames<DatabaseNetworkProtocol>());
            SQLEncryption.SetValidation(Enum.GetNames<DatabaseEncryption>());
            SQLAttestationProtocol.SetValidation(Enum.GetNames<EnclaveAttestation>());
            SQLAuthentication.SetValidation(Enum.GetNames<DatabaseAuthentication>());
            SQLConnectTimeout.SetValidation(0, DatabaseConnectionOptions.MaxTimeout);
            SQLCommandTimeout.SetValidation(0, DatabaseConnectionOptions.MaxTimeout);
            SQLPacketSize.SetValidation(0, DatabaseConnectionOptions.MaxPacketSize);
        }

        /// <summary>
        /// Applies registry settings and overrides various properties.
        /// </summary>
        private void Apply()
        {
            if (!UseSQLServer.IsSet) { return; }

            ApplyUseSQLServer();

            if (!Properties.OptionsDBsPage.Default.UseSQLServer) { return; }

            ApplySQLServerType();
            ApplySQLHost();
            ApplySQLDatabaseName();
            ApplySQLUser();
            ApplySQLPassword();
            ApplySQLReadOnly();
            ApplySQLTrustServerCertificate();
            ApplyAdvancedOptions();
        }

        private void ApplyAdvancedOptions()
        {
            Properties.OptionsDBsPage settings = Properties.OptionsDBsPage.Default;
            if (SQLConnectTimeout.IsValid) settings.SQLConnectTimeout = SQLConnectTimeout.Value;
            if (SQLCommandTimeout.IsValid) settings.SQLCommandTimeout = SQLCommandTimeout.Value;
            if (SQLPacketSize.IsValid) settings.SQLPacketSize = SQLPacketSize.Value;
            if (SQLNetworkProtocol.IsValid) settings.SQLNetworkProtocol = SQLNetworkProtocol.Value;
            if (SQLEncryption.IsValid) settings.SQLEncryption = SQLEncryption.Value;
            if (SQLHostNameInCertificate.IsSet) settings.SQLHostNameInCertificate = SQLHostNameInCertificate.Value;
            if (SQLMultipleActiveResultSets.IsSet) settings.SQLMultipleActiveResultSets = SQLMultipleActiveResultSets.Value;
            if (SQLAlwaysEncrypted.IsSet) settings.SQLAlwaysEncrypted = SQLAlwaysEncrypted.Value;
            if (SQLSecureEnclaves.IsSet) settings.SQLSecureEnclaves = SQLSecureEnclaves.Value;
            if (SQLAttestationProtocol.IsValid) settings.SQLAttestationProtocol = SQLAttestationProtocol.Value;
            if (SQLAttestationUrl.IsSet) settings.SQLAttestationUrl = SQLAttestationUrl.Value;
            if (SQLAuthentication.IsValid) settings.SQLAuthentication = SQLAuthentication.Value;
        }

        private void ApplyUseSQLServer()
        {
            Properties.OptionsDBsPage.Default.UseSQLServer = UseSQLServer.Value;
        }

        private void ApplySQLServerType()
        {
            if (SQLServerType.IsValid)
                Properties.OptionsDBsPage.Default.SQLServerType = SQLServerType.Value;
            
        }

        private void ApplySQLHost()
        {
            if (SQLHost.IsSet)
                Properties.OptionsDBsPage.Default.SQLHost = SQLHost.Value;
        }

        private void ApplySQLDatabaseName()
        {
            if (SQLDatabaseName.IsSet)
                Properties.OptionsDBsPage.Default.SQLDatabaseName = SQLDatabaseName.Value;
            
        }

        private void ApplySQLUser()
        {
            if (SQLUser.IsSet)
                Properties.OptionsDBsPage.Default.SQLUser = SQLUser.Value;
        }

        private void ApplySQLPassword()
        {
            if (SQLPassword.IsSet)
            {
                string sqlPassword = OptionPasswords.FromRegistry(SQLPassword.Value, nameof(SQLPassword), Runtime.MessageCollector);
                if (sqlPassword != null)
                    Properties.OptionsDBsPage.Default.SQLPass = sqlPassword;
            }
        }

        private void ApplySQLReadOnly()
        {
            if (SQLReadOnly.IsSet)
                Properties.OptionsDBsPage.Default.SQLReadOnly = SQLReadOnly.Value;
        }

        private void ApplySQLTrustServerCertificate()
        {
            if (SQLTrustServerCertificate.IsSet)
                Properties.OptionsDBsPage.Default.SQLTrustServerCertificate = SQLTrustServerCertificate.Value;
        }
    }
}