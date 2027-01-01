using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    public enum DatabaseNetworkProtocol
    {
        /// <summary>The driver chooses.</summary>
        Default,
        NamedPipes,
        SharedMemory,
        Tcp
    }

    public enum DatabaseEncryption
    {
        /// <summary>As without the option: encrypted, and "Trust server certificate" decides about the certificate.</summary>
        Default,

        /// <summary>The server decides whether the connection is encrypted, and its certificate is not verified.</summary>
        Optional,
        Mandatory,

        /// <summary>Encrypted from the first byte (TDS 8.0), and the certificate is always verified.</summary>
        Strict
    }

    public enum EnclaveAttestation
    {
        None,
        HostGuardianService,
        AzureAttestation
    }

    public enum DatabaseAuthentication
    {
        /// <summary>A SQL Server login, or Windows authentication without a user name.</summary>
        Default,
        EntraInteractive,
        EntraPassword,
        EntraIntegrated,
        EntraServicePrincipal,
        EntraManagedIdentity
    }

    /// <summary>
    /// The advanced options of a connection to the database. Without any of them it is the same one as before they existed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed record DatabaseConnectionOptions
    {
        internal const int MinPacketSize = 512;
        internal const int MaxPacketSize = 32767;

        /// <summary>The largest number of seconds the ODBC driver takes.</summary>
        internal const int MaxTimeout = 65534;

        /// <summary>In seconds. Zero leaves the usual one.</summary>
        public int ConnectTimeout { get; init; }

        /// <summary>In seconds. Zero leaves the usual one.</summary>
        public int CommandTimeout { get; init; }

        /// <summary>In bytes. Zero leaves it to the server.</summary>
        public int PacketSize { get; init; }

        public DatabaseNetworkProtocol NetworkProtocol { get; init; }
        public DatabaseEncryption Encryption { get; init; }
        public string HostNameInCertificate { get; init; } = "";
        public bool MultipleActiveResultSets { get; init; } = true;
        public bool AlwaysEncrypted { get; init; }
        public bool SecureEnclaves { get; init; }
        public EnclaveAttestation Attestation { get; init; }
        public string AttestationUrl { get; init; } = "";
        public DatabaseAuthentication Authentication { get; init; }

        public static DatabaseConnectionOptions FromSettings()
        {
            Properties.OptionsDBsPage settings = Properties.OptionsDBsPage.Default;
            return new DatabaseConnectionOptions
            {
                ConnectTimeout = Math.Clamp(settings.SQLConnectTimeout, 0, MaxTimeout),
                CommandTimeout = Math.Clamp(settings.SQLCommandTimeout, 0, MaxTimeout),
                PacketSize = ValidPacketSize(settings.SQLPacketSize),
                NetworkProtocol = Parse<DatabaseNetworkProtocol>(settings.SQLNetworkProtocol),
                Encryption = Parse<DatabaseEncryption>(settings.SQLEncryption),
                HostNameInCertificate = settings.SQLHostNameInCertificate ?? "",
                MultipleActiveResultSets = settings.SQLMultipleActiveResultSets,
                AlwaysEncrypted = settings.SQLAlwaysEncrypted,
                SecureEnclaves = settings.SQLSecureEnclaves,
                Attestation = Parse<EnclaveAttestation>(settings.SQLAttestationProtocol),
                AttestationUrl = settings.SQLAttestationUrl ?? "",
                Authentication = Parse<DatabaseAuthentication>(settings.SQLAuthentication)
            };
        }

        /// <summary>A name that is not known, for example from a later version, stands for the first value, which is the default.</summary>
        internal static T Parse<T>(string? name) where T : struct, Enum =>
            Enum.TryParse(name, true, out T value) && Enum.IsDefined(value) ? value : default;

        internal static int ValidPacketSize(int bytes) => bytes <= 0 ? 0 : Math.Clamp(bytes, MinPacketSize, MaxPacketSize);

        /// <summary>The address of the attestation service, in the form in which it is safe in a connection string, or null.</summary>
        internal string? ValidAttestationUrl()
        {
            if (!Uri.TryCreate(AttestationUrl.Trim(), UriKind.Absolute, out Uri? url)) return null;
            if (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp) return null;
            string address = url.AbsoluteUri;
            return url.UserInfo.Length > 0 || address.IndexOfAny([';', ',', '{', '}', '=']) >= 0 ? null : address;
        }

        /// <summary>What prevents a connection with these options, in words for the user, or null.</summary>
        internal string? Problem(bool isMySql, string server)
        {
            if (isMySql)
                return NetworkProtocol == DatabaseNetworkProtocol.SharedMemory && !IsThisComputer(server)
                    ? Language.SqlSharedMemoryOnlyLocal
                    : null;

            if (AlwaysEncrypted && SecureEnclaves && Attestation != EnclaveAttestation.None && ValidAttestationUrl() == null)
                return Language.SqlAttestationUrlInvalid;
            return null;
        }

        /// <summary>The options that the installed ODBC driver does not know yet, in words for the user, or null.</summary>
        internal string? DriverProblem(Version? installed)
        {
            if (installed == null) return null;
            List<string> missing = [];
            Needs(Encryption == DatabaseEncryption.Strict, Language.EncryptionLabel + " Strict", new Version(18, 0));
            Needs(HostNameInCertificate.Length > 0, Language.HostNameInCertificate, new Version(18, 0));
            Needs(AlwaysEncrypted && SecureEnclaves && Attestation == EnclaveAttestation.None, Language.EnclaveAttestation + " None", new Version(18, 1));
            Needs(PacketSize > 0, Language.NetworkPacketSize, new Version(18, 7));
            return missing.Count == 0 ? null : string.Format(Language.SqlOptionsNeedDriver, installed, string.Join(Environment.NewLine, missing));

            void Needs(bool isUsed, string option, Version version)
            {
                if (isUsed && installed < version) missing.Add($"{option}  ->  {version}");
            }
        }

        private static bool IsThisComputer(string server) =>
            (server ?? "").Trim().Split(':')[0].ToLowerInvariant() is "localhost" or "127.0.0.1" or ".";
    }

    /// <summary>The options of the connection cannot be used together or with the installed driver. The message says why.</summary>
    public class DatabaseOptionException(string message) : Exception(message);
}
