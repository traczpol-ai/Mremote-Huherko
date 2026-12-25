using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using HuherkoRemote.Config.Sqlite;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tools;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.UserProfiles
{
    [SupportedOSPlatform("windows")]
    public class EncryptedSqliteConnectionProfileProviderTests
    {
        private string _databasePath;

        [SetUp]
        public void SetUp()
        {
            _databasePath = Path.Combine(Path.GetTempPath(), $"huherko_connection_profile_{Guid.NewGuid()}.db");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_databasePath))
                File.Delete(_databasePath);
        }

        [Test]
        public void SaveAndLoad_RoundTripsConnectionsWithoutStoringPlaintext()
        {
            const string connections = "<Connections><Node Name=\"Sensitive server\" /></Connections>";
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
            {
                provider.Save(connections);
                Assert.That(provider.Load(), Is.EqualTo(connections));
            }

            byte[] databaseBytes = File.ReadAllBytes(_databasePath);
            string databaseText = System.Text.Encoding.UTF8.GetString(databaseBytes);
            Assert.That(databaseText, Does.Not.Contain("Sensitive server"));
        }

        [Test]
        public void Save_WithReadOnlyAccess_IsRejected()
        {
            using EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.ReadOnly);

            Assert.Throws<UnauthorizedAccessException>(() => provider.Save("<Connections />"));
        }

        [Test]
        public void DataOfAnEarlierVersionIsReadAndReplacedByTheNextSave()
        {
            AeadCryptographyProvider earlier = new() { KeyDerivationIterations = 20_000 };
            string data = earlier.Encrypt("<Connections />", "profile password".ConvertToSecureString());
            CreateProvider(ProfileAccessLevel.ReadOnly).Dispose();
            Execute($"INSERT INTO connection_data VALUES (1, '{data}', 'AES', 'GCM', 20000, '2026-01-01');");

            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.ReadOnly))
                Assert.That(provider.Load(), Is.EqualTo("<Connections />"));
            Assert.That(StoredData(), Is.EqualTo(data));

            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
                provider.Save(provider.Load());
            Assert.That(StoredData(), Does.StartWith("Pbkdf2Sha256:600000:"));
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.ReadOnly))
                Assert.That(provider.Load(), Is.EqualTo("<Connections />"));
        }

        [Test]
        public void TheSaltIsNewInEverySessionAndTheNonceInEverySave()
        {
            string[] stored = new string[3];
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
            {
                provider.Save("<Connections />");
                stored[0] = StoredData();
                provider.Save("<Connections />");
                stored[1] = StoredData();
            }
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
                provider.Save("<Connections />");
            stored[2] = StoredData();

            Assert.That(stored, Is.Unique);
            Assert.That(stored[2].Split(':')[2], Is.Not.EqualTo(stored[0].Split(':')[2]));
        }

        [Test]
        public void AProfileIsReadWhenTheOptionsNameAnotherCipher()
        {
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
                provider.Save("<Connections />");

            using EncryptedSqliteConnectionProfileProvider reopened = new(_databasePath,
                new CryptoProviderFactory(BlockCipherEngines.Serpent, BlockCipherModes.EAX).Build(),
                "profile password".ConvertToSecureString(), ProfileAccessLevel.Write);
            Assert.That(reopened.Load(), Is.EqualTo("<Connections />"));

            reopened.Save("<Connections />");
            Assert.That(reopened.Load(), Is.EqualTo("<Connections />"));
            Assert.That(Execute("SELECT cipher_engine FROM connection_data;"), Is.EqualTo("Serpent"));
        }

        // Fewer iterations, too many of them, another algorithm, and damaged parts
        [TestCase("Pbkdf2Sha256:1000:{0}:{1}")]
        [TestCase("Pbkdf2Sha256:2000000000:{0}:{1}")]
        [TestCase("Pbkdf2Sha256:99999999999:{0}:{1}")]
        [TestCase("Pbkdf2Sha256:x:{0}:{1}")]
        [TestCase("Other:600000:{0}:{1}")]
        [TestCase("Pbkdf2Sha256:600000:AAAA:{1}")]
        [TestCase("Pbkdf2Sha256:600000:{0}")]
        [TestCase("Pbkdf2Sha256:600000:{0}:x")]
        public void ChangedParametersAreRefused(string format)
        {
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
                provider.Save("<Connections />");
            string[] parts = StoredData().Split(':');
            Execute($"UPDATE connection_data SET encrypted_data = '{string.Format(format, parts[2], parts[3])}';");

            using EncryptedSqliteConnectionProfileProvider changed = CreateProvider(ProfileAccessLevel.Write);
            Assert.That(() => changed.Load(), Throws.TypeOf<CryptographicException>());
        }

        private string StoredData() => (string)Execute("SELECT encrypted_data FROM connection_data;");

        private object Execute(string sql)
        {
            using SqliteConnection connection = new(_databasePath);
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

        [Test]
        public void Load_WithWrongPassword_FailsAuthentication()
        {
            using (EncryptedSqliteConnectionProfileProvider provider = CreateProvider(ProfileAccessLevel.Write))
                provider.Save("<Connections />");

            AeadCryptographyProvider cryptographyProvider = new() { KeyDerivationIterations = 10_000 };
            using EncryptedSqliteConnectionProfileProvider wrongPasswordProvider = new(
                _databasePath,
                cryptographyProvider,
                "wrong password".ConvertToSecureString(),
                ProfileAccessLevel.ReadOnly);

            Assert.Throws<CryptographicException>(() => wrongPasswordProvider.Load());
        }

        private EncryptedSqliteConnectionProfileProvider CreateProvider(ProfileAccessLevel accessLevel)
        {
            AeadCryptographyProvider cryptographyProvider = new() { KeyDerivationIterations = 10_000 };
            return new EncryptedSqliteConnectionProfileProvider(
                _databasePath,
                cryptographyProvider,
                "profile password".ConvertToSecureString(),
                accessLevel);
        }
    }
}
