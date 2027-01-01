using System;
using System.Data.Odbc;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// A helper class for testing database connectivity.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class DatabaseConnectionTester
    {
        public virtual async Task<ConnectionTestResult> TestConnectivity(string type, string server, string database, string username, string password, bool trustServerCertificate, DatabaseConnectionOptions? options = null)
        {
            try
            {
                using IDatabaseConnector dbConnector = DatabaseConnectorFactory.DatabaseConnector(type, server, database, username, password, trustServerCertificate, options: options);
                await dbConnector.ConnectAsync();
                return ConnectionTestResult.ConnectionSucceded;
            }
            catch (Exception ex)
            {
                return ResultFor(ex);
            }
        }

        /// <summary>What the certificate validation of .NET (SslStream) reports, which the MySQL client uses.</summary>
        private static readonly string[] CertificateFailures =
        [
            "remote certificate",
            "Certificate failed chain validation",
            "Certificate name mismatch",
            "Certificate not available while validating",
            // A MySQL server without a certificate: the same choice lets the user go on.
            "does not support SSL connections",
        ];

        /// <summary>
        /// What Windows reports for a certificate that is not accepted: SEC_E_WRONG_PRINCIPAL, SEC_E_UNTRUSTED_ROOT,
        /// SEC_E_CERT_UNKNOWN, SEC_E_CERT_EXPIRED, SEC_E_CERT_WRONG_USAGE, CERT_E_EXPIRED, CERT_E_UNTRUSTEDROOT and
        /// CERT_E_CN_NO_MATCH. The texts are in the language of Windows.
        /// </summary>
        private static readonly uint[] CertificateErrors =
        [
            0x80090322, 0x80090325, 0x80090327, 0x80090328, 0x80090349, 0x800B0101, 0x800B0109, 0x800B010F,
        ];

        internal static ConnectionTestResult ResultFor(Exception ex)
        {
            if (ex is SqlServerOdbcDriverMissingException)
                return ConnectionTestResult.OdbcDriverMissing;
            if (ex is OdbcException odbcException)
                return ResultFor(odbcException.Errors.Cast<OdbcError>().Select(error => (error.SQLState, error.NativeError, error.Message)).ToArray());

            string message = ex.Message;
            if (IsCertificateFailure(ex))
                return ConnectionTestResult.ServerCertificateNotTrusted;
            if (message.Contains("server was not found", StringComparison.OrdinalIgnoreCase)
                || message.Contains("network-related", StringComparison.OrdinalIgnoreCase)
                || message.Contains("instance-specific", StringComparison.OrdinalIgnoreCase))
                return ConnectionTestResult.ServerNotAccessible;
            if (message.Contains("Cannot open database", StringComparison.OrdinalIgnoreCase)
                || message.Contains("Unknown database", StringComparison.OrdinalIgnoreCase))
                return ConnectionTestResult.UnknownDatabase;
            if (message.Contains("Login failed", StringComparison.OrdinalIgnoreCase)
                || message.Contains("Access denied", StringComparison.OrdinalIgnoreCase))
                return ConnectionTestResult.CredentialsRejected;
            return ConnectionTestResult.UnknownError;
        }

        /// <summary>
        /// The errors of the ODBC driver for Microsoft SQL Server, by their numbers: the driver and Windows translate the texts.
        /// </summary>
        internal static ConnectionTestResult ResultFor((string SqlState, int NativeError, string Message)[] errors)
        {
            // The number of a wrong name in the certificate is also the one of a Kerberos error of Windows authentication.
            if (errors.Any(error => CertificateErrors.Contains(unchecked((uint)error.NativeError))
                                    && !error.Message.Contains("SSPI", StringComparison.OrdinalIgnoreCase)))
                return ConnectionTestResult.ServerCertificateNotTrusted;
            // "Cannot open database" comes together with "Login failed"
            if (errors.Any(error => error.NativeError == 4060))
                return ConnectionTestResult.UnknownDatabase;
            if (errors.Any(error => error.SqlState == "28000"))
                return ConnectionTestResult.CredentialsRejected;
            if (errors.Any(error => error.SqlState is "08001" or "08S01" or "HYT00" or "HYT01"))
                return ConnectionTestResult.ServerNotAccessible;
            return ConnectionTestResult.UnknownError;
        }

        /// <summary>
        /// Only errors of the TLS layer count: the word certificate alone can be part of a login
        /// or database name in an ordinary failure.
        /// </summary>
        internal static bool IsCertificateFailure(Exception ex)
        {
            for (Exception? current = ex; current != null; current = current.InnerException)
            {
                string message = current.Message;

                // If Windows does not accept the certificate, the MySQL client looks for a file with the authority to
                // compare it with. We never name one, so it only complains about the missing file.
                if (current is MySqlException { InnerException: FileNotFoundException })
                    return true;

                // The native network layer reports TLS failures under the SSL provider, a server name
                // that does not match the certificate as the target principal name. Outside it that
                // phrase is a Kerberos error of Windows authentication, not a certificate one.
                if (message.Contains("provider: SSL Provider", StringComparison.OrdinalIgnoreCase)
                    && (message.Contains("certificate", StringComparison.OrdinalIgnoreCase)
                        || message.Contains("target principal name", StringComparison.OrdinalIgnoreCase)))
                    return true;

                if (CertificateFailures.Any(failure => message.Contains(failure, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }

            return false;
        }
    }
}
