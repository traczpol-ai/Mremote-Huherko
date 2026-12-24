using System;
using System.Runtime.Versioning;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.Settings
{
    /// <summary>
    /// Earlier versions accepted any certificate of a Microsoft SQL Server they signed in to with a
    /// SQL Server login. The certificate is now verified unless the user chose to trust it. A login
    /// that was already set up keeps the earlier behaviour, so that a server with a self-signed
    /// certificate stays reachable, and the user is told how to turn verification on.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlCertificateTrustMigration
    {
        /// <summary>
        /// Decides the option once, from the options as they were saved. Has to run after the options
        /// of an earlier version are carried over and before registry settings are applied.
        /// </summary>
        internal static void RunIfNeeded(Properties.OptionsDBsPage settings, MessageCollector messageCollector)
        {
            try
            {
                if (settings.SQLTrustServerCertificateMigrated) return;

                bool keepTrust = HasSqlServerLogin(settings);
                if (keepTrust)
                    settings.SQLTrustServerCertificate = true;
                settings.SQLTrustServerCertificateMigrated = true;

                if (keepTrust)
                    messageCollector.AddMessage(MessageClass.WarningMsg, Language.SqlTrustServerCertificateKept);

                // Both values in one save: a start that fails before it decides again from the same options.
                settings.Save();
            }
            catch (Exception ex)
            {
                messageCollector.AddExceptionMessage("Migrating the SQL Server certificate option failed", ex);
            }
        }

        /// <summary>
        /// A server and a user name for anything but MySQL or ODBC: what DatabaseConnectorFactory opens
        /// with a SQL Server login. Windows authentication, stored as an empty user name, has always
        /// verified the certificate. A login that is switched off for now counts too.
        /// </summary>
        private static bool HasSqlServerLogin(Properties.OptionsDBsPage settings)
        {
            string serverType = settings.SQLServerType ?? string.Empty;

            return !string.IsNullOrWhiteSpace(settings.SQLHost)
                   && !string.IsNullOrEmpty(settings.SQLUser)
                   && !serverType.StartsWith("mysql", StringComparison.OrdinalIgnoreCase)
                   && !serverType.Equals("odbc", StringComparison.OrdinalIgnoreCase);
        }
    }
}
