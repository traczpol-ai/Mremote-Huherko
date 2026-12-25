using System.Runtime.Versioning;
using Microsoft.Win32;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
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