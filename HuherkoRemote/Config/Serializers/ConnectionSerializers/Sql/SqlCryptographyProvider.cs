using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Security;
using System.Text;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    /// <summary>
    /// The cryptography of a connection list in a database, the same as in a connections file 3.0: AES-256-GCM under one key
    /// for the whole list, derived with PBKDF2-HMAC-SHA256. tblRoot names the method, the iterations and the salt. Every value
    /// starts with <see cref="Prefix"/>, so that it is never taken for one with the earlier encryption or for plain text, and it
    /// is bound to its row and column, so that it cannot be read from another place.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class SqlCryptographyProvider : ICryptographyProvider
    {
        public const string Prefix = "v2:";

        public const string KdfAlgorithm = DerivedKeyCryptographyProvider.KdfAlgorithmName;

        private const string MarkerColumn = "Protected";

        /// <summary>What <c>Password</c>, <c>RDGatewayPassword</c> and <c>VNCProxyPassword</c> have room for.</summary>
        private const int ColumnLength = 1024;

        private static readonly object CacheLock = new();
        private static SqlCryptographyProvider _last;

        private readonly DerivedKeyCryptographyProvider _provider;

        private SqlCryptographyProvider(byte[] salt, int iterations)
        {
            _provider = new DerivedKeyCryptographyProvider(salt, iterations);
        }

        /// <summary>The columns of tblCons that are encrypted.</summary>
        public static IReadOnlyList<string> SecretColumns { get; } = ["Password", "RDGatewayPassword", "VNCProxyPassword", "RDGatewayAccessToken"];

        public int BlockSizeInBytes => _provider.BlockSizeInBytes;

        public BlockCipherEngines CipherEngine => _provider.CipherEngine;

        public BlockCipherModes CipherMode => _provider.CipherMode;

        /// <summary>Fixed, because it stands in the database.</summary>
        public int KeyDerivationIterations
        {
            get => _provider.KeyDerivationIterations;
            set => throw new NotSupportedException();
        }

        public string Salt => Convert.ToBase64String(_provider.GetSalt());

        /// <summary>With a new salt, for a new list or a new master password.</summary>
        public static SqlCryptographyProvider CreateNew() =>
            Remember(new SqlCryptographyProvider(DerivedKeyCryptographyProvider.NewSalt(), DerivedKeyCryptographyProvider.DefaultIterations));

        /// <summary>The cryptography that tblRoot names. If it names none, it is the one of earlier versions.</summary>
        /// <exception cref="EncryptionException">The entries are damaged, or of a later version.</exception>
        public static ICryptographyProvider For(SqlConnectionListMetaData metaData)
        {
            if (metaData.HasEarlierEncryption)
            {
                // Without the entries that go with it, the value cannot be read. The weaker encryption is not a way out.
                if (metaData.Protected.StartsWith(Prefix, StringComparison.Ordinal))
                    throw new EncryptionException(Language.ErrorSqlEncryptionSettings);
                return new LegacyRijndaelCryptographyProvider();
            }

            byte[] salt;
            try
            {
                salt = Convert.FromBase64String(metaData.KdfSalt ?? "");
            }
            catch (FormatException ex)
            {
                throw new EncryptionException(Language.ErrorSqlEncryptionSettings, ex);
            }

            if (metaData.KdfAlgorithm != KdfAlgorithm
                || metaData.CipherMode != nameof(BlockCipherModes.GCM)
                || metaData.KdfIterations is < DerivedKeyCryptographyProvider.MinimumIterations or > DerivedKeyCryptographyProvider.MaximumIterations
                || salt.Length != DerivedKeyCryptographyProvider.SaltSizeInBytes)
                throw new EncryptionException(Language.ErrorSqlEncryptionSettings);

            lock (CacheLock)
            {
                if (_last?.KeyDerivationIterations == metaData.KdfIterations && _last.Salt == metaData.KdfSalt)
                    return _last;
            }

            return Remember(new SqlCryptographyProvider(salt, metaData.KdfIterations));
        }

        /// <summary>Whether the password is the one of the list.</summary>
        public static bool IsKeyOf(SqlConnectionListMetaData metaData, ICryptographyProvider provider, SecureString password)
        {
            try
            {
                return XmlConnectionsDecryptor.IsProtectionMarker(provider.Decrypt(metaData.Protected, password));
            }
            catch (EncryptionException)
            {
                return false;
            }
        }

        /// <summary>Encrypts a value of tblCons.</summary>
        public static string EncryptSecret(ICryptographyProvider provider, string plainText, SecureString key, string constantId, string column)
        {
            if (provider is not SqlCryptographyProvider current)
                return provider.Encrypt(plainText, key);
            if (string.IsNullOrEmpty(plainText))
                return "";

            string result = Prefix + current._provider.Encrypt(plainText, key, PlaceOf(constantId, column));
            // Not left to the server: MySQL can be set up to cut off what is too long.
            if (result.Length > ColumnLength && column != "RDGatewayAccessToken")
                throw new EncryptionException(string.Format(Language.ErrorSqlPasswordTooLong, column));
            return result;
        }

        /// <summary>Decrypts a value of tblCons.</summary>
        /// <exception cref="EncryptionException">The value is damaged or was not encrypted for this place with this key.</exception>
        public static string DecryptSecret(ICryptographyProvider provider, string stored, SecureString key, string constantId, string column)
        {
            if (string.IsNullOrEmpty(stored))
                return "";
            if (provider is SqlCryptographyProvider current)
                return current.Decrypt(stored, key, PlaceOf(constantId, column));

            string plainText = provider.Decrypt(stored, key);
            // The earlier encryption does not notice every damaged value, but the result is hardly ever text then.
            if (plainText.Contains('\uFFFD'))
                throw new EncryptionException(Language.ErrorDecryptionFailed);
            return plainText;
        }

        /// <summary>For the value of tblRoot that shows whether a password is right.</summary>
        public string Encrypt(string plainText, SecureString encryptionKey) =>
            string.IsNullOrEmpty(plainText) ? "" : Prefix + _provider.Encrypt(plainText, encryptionKey, PlaceOf("", MarkerColumn));

        /// <summary>For the value of tblRoot that shows whether a password is right.</summary>
        public string Decrypt(string cipherText, SecureString decryptionKey) => Decrypt(cipherText, decryptionKey, PlaceOf("", MarkerColumn));

        private string Decrypt(string stored, SecureString key, byte[] place)
        {
            if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
                throw new EncryptionException(Language.ErrorDecryptionFailed);
            return _provider.Decrypt(stored[Prefix.Length..], key, place);
        }

        private static byte[] PlaceOf(string constantId, string column) => Encoding.UTF8.GetBytes($"{column}\n{constantId}");

        /// <summary>Every change of a connection is saved at once. Without this, each time would derive the same key again.</summary>
        private static SqlCryptographyProvider Remember(SqlCryptographyProvider provider)
        {
            SqlCryptographyProvider previous;
            lock (CacheLock)
            {
                previous = _last;
                _last = provider;
            }

            // Only forgets its key. A save that still uses it would derive it again.
            previous?._provider.Dispose();
            return provider;
        }
    }
}
