using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Encrypts the passwords of a connection list in a database anew, from the encryption of earlier versions to
    /// <see cref="SqlCryptographyProvider"/>. Never done without the consent of the user, because no earlier program can read the
    /// list afterwards. All of it is one transaction: either everything is changed, or nothing.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlEncryptionUpgrade
    {
        /// <summary>Called after each step, with its name. For tests that interrupt it.</summary>
        internal static Action<string> StepDone { get; set; } = _ => { };

        /// <summary>Whether the list still has the encryption of earlier versions, and could be changed.</summary>
        public static bool IsPossible(IDatabaseConnector connector)
        {
            if (!connector.IsConnected) connector.Connect();
            SqlConnectionListMetaData metaData = ConnectionListLock.RetryAfterDeadlock(() => SqlDatabaseMetaDataRetriever.ReadMetaData(connector));
            return metaData is { HasEarlierEncryption: true } && metaData.ConfVersion == SqlDatabaseVersionVerifier.CurrentVersion;
        }

        /// <param name="key">The master password, or the default one if the list has none.</param>
        /// <returns>The names of the copies of the tables, or none if another client was faster.</returns>
        /// <exception cref="EncryptionException">A password cannot be read, or the key is wrong. Nothing was changed.</exception>
        /// <exception cref="TimeoutException">Another client kept the list locked. Nothing was changed.</exception>
        public static IReadOnlyList<string> Run(IDatabaseConnector connector, SecureString key)
        {
            if (!connector.IsConnected) connector.Connect();

            using DatabaseSetupLock setupLock = new(connector);
            if (!IsPossible(connector)) return [];

            // Derived before the list is locked, because it takes a moment.
            SqlCryptographyProvider cryptography = SqlCryptographyProvider.CreateNew();
            cryptography.Encrypt(XmlConnectionsDecryptor.ProtectedMarker, key);

            IReadOnlyList<string> backup = SqlEncryptionBackup.NewNames(connector);
            bool isChanged = false;
            try
            {
                SqlEncryptionBackup.CreateEmpty(connector, backup);
                ConnectionListLock.Run(connector, transaction => isChanged = Change(connector, transaction, cryptography, key, backup));
            }
            catch
            {
                // Here and not in a finally block: after a success they are the backup.
                DeleteEmptyBackup(connector, backup);
                throw;
            }

            if (isChanged) return backup;
            DeleteEmptyBackup(connector, backup);
            return [];
        }

        private static bool Change(IDatabaseConnector connector, DbTransaction transaction, SqlCryptographyProvider cryptography, SecureString key, IReadOnlyList<string> backup)
        {
            SqlConnectionListMetaData metaData = SqlDatabaseMetaDataRetriever.ReadMetaData(connector, transaction);
            if (metaData is not { HasEarlierEncryption: true }) return false;

            ICryptographyProvider earlier = SqlCryptographyProvider.For(metaData);
            string marker;
            try
            {
                marker = earlier.Decrypt(metaData.Protected, key);
            }
            catch (EncryptionException ex)
            {
                throw new EncryptionException(Language.ErrorSqlEncryptionWrongKey, ex);
            }

            if (!XmlConnectionsDecryptor.IsProtectionMarker(marker)) throw new EncryptionException(Language.ErrorSqlEncryptionWrongKey);

            SqlEncryptionBackup.Fill(connector, backup, transaction);
            StepDone("backup");

            List<Row> rows = ReadRows(connector, transaction, earlier, key);
            foreach (Row row in rows) WriteRow(connector, transaction, cryptography, key, row);
            StepDone("connections");

            WriteRoot(connector, transaction, cryptography, cryptography.Encrypt(marker, key));
            SqlConnectionsSaver.UpdateUpdatesTable(connector, transaction);
            StepDone("root");

            Verify(connector, transaction, key, rows);
            StepDone("verified");
            return true;
        }

        /// <summary>Everything in clear text, or nothing if one value cannot be decrypted.</summary>
        private static List<Row> ReadRows(IDatabaseConnector connector, DbTransaction transaction, ICryptographyProvider cryptography, SecureString key)
        {
            List<Row> rows = [];
            List<string> unreadable = [];
            using DbCommand command = connector.DbCommand($"SELECT ConstantID, Name, {string.Join(", ", SqlCryptographyProvider.SecretColumns)} FROM tblCons");
            command.Transaction = transaction;
            using DbDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                Row row = new(reader.GetString(0), reader.GetString(1), []);
                foreach (string column in SqlCryptographyProvider.SecretColumns)
                {
                    if (reader[column] is not string { Length: > 0 } stored) continue;
                    try
                    {
                        row.Secrets[column] = SqlCryptographyProvider.DecryptSecret(cryptography, stored, key, row.ConstantId, column);
                    }
                    catch (EncryptionException)
                    {
                        unreadable.Add($"{row.Name} ({column})");
                    }
                }

                if (row.Secrets.Count > 0) rows.Add(row);
            }

            if (unreadable.Count > 0)
                throw new EncryptionException(string.Format(Language.ErrorSqlEncryptionUnreadable, string.Join(Environment.NewLine, unreadable)));
            return rows;
        }

        private static void WriteRow(IDatabaseConnector connector, DbTransaction transaction, ICryptographyProvider cryptography, SecureString key, Row row)
        {
            (string, object)[] values;
            try
            {
                values = [.. row.Secrets.Select(secret => ($"@{secret.Key}", (object)SqlCryptographyProvider.EncryptSecret(cryptography, secret.Value, key, row.ConstantId, secret.Key))), ("@ConstantID", row.ConstantId)];
            }
            catch (EncryptionException ex)
            {
                throw new EncryptionException($"{row.Name}: {ex.Message}", ex);
            }

            using DbCommand command = connector.ParameterizedCommand(
                $"UPDATE tblCons SET {string.Join(", ", row.Secrets.Keys.Select(column => $"{column} = @{column}"))} WHERE ConstantID = @ConstantID", values);
            command.Transaction = transaction;
            if (command is System.Data.Odbc.OdbcCommand odbc) SqlDataProvider.SendTextAsUnicode(odbc);
            // -1 is no answer: DatabaseSetupLock turns off the counting in SQL Server. What was stored is checked at the end.
            if (command.ExecuteNonQuery() is not (1 or -1)) throw new InvalidOperationException($"The connection {row.ConstantId} was not changed.");
        }

        private static void WriteRoot(IDatabaseConnector connector, DbTransaction transaction, SqlCryptographyProvider cryptography, string marker)
        {
            using DbCommand command = connector.ParameterizedCommand(
                "UPDATE tblRoot SET Protected = @Protected, KdfAlgorithm = @KdfAlgorithm, KdfIterations = @KdfIterations, KdfSalt = @KdfSalt, CipherMode = @CipherMode",
                ("@Protected", marker),
                ("@KdfAlgorithm", SqlCryptographyProvider.KdfAlgorithm),
                ("@KdfIterations", cryptography.KeyDerivationIterations),
                ("@KdfSalt", cryptography.Salt),
                ("@CipherMode", cryptography.CipherMode.ToString()));
            command.Transaction = transaction;
            command.ExecuteNonQuery();
        }

        /// <summary>Reads what the server really stored, before it becomes final.</summary>
        private static void Verify(IDatabaseConnector connector, DbTransaction transaction, SecureString key, List<Row> expected)
        {
            SqlConnectionListMetaData metaData = SqlDatabaseMetaDataRetriever.ReadMetaData(connector, transaction);
            ICryptographyProvider cryptography = SqlCryptographyProvider.For(metaData);
            Dictionary<string, Row> stored = ReadRows(connector, transaction, cryptography, key).ToDictionary(row => row.ConstantId);

            bool isSame = SqlCryptographyProvider.IsKeyOf(metaData, cryptography, key) && expected.All(row =>
                // A value with nothing but spaces was stored as it is, and is read as nothing.
                row.Secrets.Where(secret => secret.Value.Length > 0).All(secret =>
                    stored.TryGetValue(row.ConstantId, out Row other) && other.Secrets.TryGetValue(secret.Key, out string value) && value == secret.Value));
            if (!isSame) throw new EncryptionException(Language.ErrorSqlEncryptionNotVerified);
        }

        private static void DeleteEmptyBackup(IDatabaseConnector connector, IReadOnlyList<string> names)
        {
            // In SQL Server they are part of the transaction.
            if (connector is not MySqlDatabaseConnector || !connector.IsConnected) return;
            try
            {
                SqlEncryptionBackup.Delete(connector, SqlEncryptionBackup.Find(connector).Where(name => names.Contains(name, StringComparer.OrdinalIgnoreCase)));
            }
            catch (DbException ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("Empty copies of the tables could not be deleted", ex, MessageClass.WarningMsg);
            }
        }

        private sealed record Row(string ConstantId, string Name, Dictionary<string, string> Secrets);
    }
}
