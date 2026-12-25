using System;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using HuherkoRemote.Config.Sqlite;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Config.UserProfiles
{
    /// <summary>
    /// The connections of a profile, encrypted with the password of the profile. The key is derived like the one of a
    /// connections file, see <see cref="DerivedKeyCryptographyProvider"/>. Its algorithm, iterations and salt stand in front
    /// of the data, separated by colons, which base64 does not contain: data without them was written by an earlier version
    /// and is still read. The next save replaces it.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class EncryptedSqliteConnectionProfileProvider : IConnectionProfileDataProvider, IDisposable
    {
        private readonly ICryptographyProvider _cryptographyProvider;
        private readonly SecureString _encryptionKey;
        private readonly ProfileAccessLevel _accessLevel;
        private readonly SqliteConnection _connection;
        // Keeps the key, so that it is derived once and not at every save.
        private DerivedKeyCryptographyProvider _saveProvider;

        /// <param name="cryptographyProvider">Names the cipher that is used for saving.</param>
        internal EncryptedSqliteConnectionProfileProvider(
            string databasePath,
            ICryptographyProvider cryptographyProvider,
            SecureString encryptionKey,
            ProfileAccessLevel accessLevel)
        {
            if (string.IsNullOrWhiteSpace(databasePath))
                throw new ArgumentException("A profile database path is required.", nameof(databasePath));
            _cryptographyProvider = cryptographyProvider ?? throw new ArgumentNullException(nameof(cryptographyProvider));
            if (encryptionKey is null || encryptionKey.Length == 0)
                throw new ArgumentException("An encryption key is required.", nameof(encryptionKey));
            if (accessLevel < ProfileAccessLevel.ReadOnly)
                throw new UnauthorizedAccessException("Read access to the connection profile is required.");

            string directory = Path.GetDirectoryName(databasePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            _encryptionKey = encryptionKey.Copy();
            _encryptionKey.MakeReadOnly();
            _accessLevel = accessLevel;
            _connection = new SqliteConnection(databasePath);
            try
            {
                _connection.Open();
                Initialize();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public string Load()
        {
            using SqliteCommand command = _connection.CreateCommand();
            command.CommandText = """
                SELECT encrypted_data, cipher_engine, cipher_mode, kdf_iterations
                FROM connection_data WHERE id = 1;
                """;
            using SqliteDataReader reader = command.ExecuteReader();
            if (!reader.Read())
                return null;

            string encryptedData = reader.GetString(0);
            string cipherEngine = reader.GetString(1);
            string cipherMode = reader.GetString(2);
            // The options may name another cipher by now.
            if (!Enum.TryParse(cipherEngine, out BlockCipherEngines engine) || !Enum.IsDefined(engine) ||
                !Enum.TryParse(cipherMode, out BlockCipherModes mode) || !Enum.IsDefined(mode))
            {
                throw new CryptographicException("The connection profile uses an unsupported encryption algorithm.");
            }

            CryptoProviderFactory cipher = new(engine, mode);
            try
            {
                string[] parts = encryptedData.Split(':');
                if (parts.Length == 1)
                {
                    ICryptographyProvider earlier = cipher.Build();
                    earlier.KeyDerivationIterations = reader.GetInt32(3);
                    return earlier.Decrypt(encryptedData, _encryptionKey);
                }

                if (parts.Length != 4 || parts[0] != DerivedKeyCryptographyProvider.KdfAlgorithmName)
                    throw new CryptographicException("The connection profile uses an unsupported key derivation.");
                using DerivedKeyCryptographyProvider provider = cipher.BuildWithKeyDerivedOnce(Convert.FromBase64String(parts[2]),
                    int.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture));
                return provider.Decrypt(parts[3], _encryptionKey);
            }
            catch (Exception ex) when (ex is EncryptionException or FormatException or OverflowException or ArgumentException)
            {
                throw new CryptographicException("The connection profile could not be decrypted.", ex);
            }
        }

        public void Save(string serializedConnections)
        {
            if (_accessLevel < ProfileAccessLevel.Write)
                throw new UnauthorizedAccessException("Write access to the connection profile is required.");
            if (serializedConnections is null)
                throw new ArgumentNullException(nameof(serializedConnections));

            _saveProvider ??= new CryptoProviderFactory(_cryptographyProvider.CipherEngine, _cryptographyProvider.CipherMode)
                .BuildWithKeyDerivedOnce(DerivedKeyCryptographyProvider.NewSalt(), DerivedKeyCryptographyProvider.DefaultIterations);
            string encryptedData = string.Join(':', DerivedKeyCryptographyProvider.KdfAlgorithmName,
                _saveProvider.KeyDerivationIterations.ToString(CultureInfo.InvariantCulture),
                Convert.ToBase64String(_saveProvider.GetSalt()), _saveProvider.Encrypt(serializedConnections, _encryptionKey));
            using SqliteCommand command = _connection.CreateCommand();
            command.CommandText = """
                INSERT INTO connection_data
                    (id, encrypted_data, cipher_engine, cipher_mode, kdf_iterations, updated_at)
                VALUES
                    (1, @data, @cipherEngine, @cipherMode, @iterations, @updatedAt)
                ON CONFLICT(id) DO UPDATE SET
                    encrypted_data = excluded.encrypted_data,
                    cipher_engine = excluded.cipher_engine,
                    cipher_mode = excluded.cipher_mode,
                    kdf_iterations = excluded.kdf_iterations,
                    updated_at = excluded.updated_at;
                """;
            command.Parameters.AddWithValue("@data", encryptedData);
            command.Parameters.AddWithValue("@cipherEngine", _saveProvider.CipherEngine.ToString());
            command.Parameters.AddWithValue("@cipherMode", _saveProvider.CipherMode.ToString());
            command.Parameters.AddWithValue("@iterations", _saveProvider.KeyDerivationIterations);
            command.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("O"));
            command.ExecuteNonQuery();
        }

        public void Dispose()
        {
            _connection.Dispose();
            _saveProvider?.Dispose();
            _encryptionKey.Dispose();
        }

        private void Initialize()
        {
            using SqliteCommand command = _connection.CreateCommand();
            command.CommandText = """
                PRAGMA busy_timeout = 5000;
                PRAGMA journal_mode = WAL;
                CREATE TABLE IF NOT EXISTS connection_data (
                    id INTEGER PRIMARY KEY CHECK (id = 1),
                    encrypted_data TEXT NOT NULL,
                    cipher_engine TEXT NOT NULL,
                    cipher_mode TEXT NOT NULL,
                    kdf_iterations INTEGER NOT NULL,
                    updated_at TEXT NOT NULL
                );
                """;
            command.ExecuteNonQuery();
        }
    }
}
