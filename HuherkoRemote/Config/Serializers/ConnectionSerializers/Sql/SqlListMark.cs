using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    /// <summary>
    /// Shows whether a connection list in a database was changed without its master password, as
    /// <see cref="Xml.ConnectionsFileMark"/> does for a file. The Protected value of tblRoot contains the hash of everything in
    /// tblCons, the ID of the list and the number of the save. That value is encrypted and authenticated, so none of it can be
    /// replaced, taken out or moved to another list without the key.
    /// <para>
    /// One mark for the whole list is enough, because every save replaces the whole list under <see cref="ConnectionListLock"/>,
    /// and programs that do not know the mark refuse to save to this version of the tables. Lists with the encryption of earlier
    /// versions and lists without a master password have none: there, everybody could make a valid one.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlListMark
    {
        private const string Format = "db1";
        private const string Unconfirmed = "unconfirmed";

        /// <summary>Set by the server, or only about the time of a change.</summary>
        private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase) { "ID", "LastChange" };

        /// <param name="ListId">The same as long as the list exists.</param>
        /// <param name="Save">Goes up with every save.</param>
        internal sealed record Mark(string Hash, string ListId, long Save, bool IsUnconfirmed);

        /// <param name="Hash">Of what is stored now.</param>
        /// <param name="Mark">Null if there is none, or none of this format.</param>
        /// <param name="IsOlder">The list was as it is now, but this computer has seen a later save.</param>
        internal sealed record State(ConnectionListContent Content, string Hash, Mark Mark, bool IsOlder);

        /// <summary>Whether a list has a key of its own, which a mark needs.</summary>
        internal static bool IsPossible(ICryptographyProvider provider, SecureString key) =>
            provider is SqlCryptographyProvider && key.ConvertToUnsecureString() != new RootNodeInfo(RootNodeType.Connection).DefaultPassword;

        /// <summary>What comes after the earlier text in the Protected value.</summary>
        internal static string Write(Mark mark) =>
            string.Create(CultureInfo.InvariantCulture, $"|{Format}:{mark.Hash}:{mark.ListId}:{mark.Save}{(mark.IsUnconfirmed ? ":" + Unconfirmed : "")}");

        /// <returns>Null if the value has no mark. The hash is empty in one that only a later version can read.</returns>
        internal static Mark Read(string value)
        {
            int start = value.IndexOf('|');
            if (start < 0) return null;
            string[] parts = value[(start + 1)..].Split(':');
            return parts.Length >= 4 && parts[0] == Format && long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long save)
                ? new Mark(parts[1], parts[2], save, parts.Length > 4)
                : new Mark("", "", 0, false);
        }

        /// <param name="rows">All of tblCons, as the server returns it.</param>
        /// <param name="loginMode">The ID of the database if every user has logins of their own, otherwise null</param>
        /// <param name="version">Of the tables. In those of a later version, every column counts that is not empty.</param>
        internal static string HashOf(IDatabaseConnector connector, DataTable rows, string loginMode, Version version)
        {
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            // Otherwise the tables of another database with the same master password could be put in the place of these.
            Add('d', SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector).ToLowerInvariant());
            Add('m', loginMode ?? "");
            bool isLater = version > SqlDatabaseVersionVerifier.VersionFor(true);
            HashSet<string> known = DatabaseSetup.ExpectedColumns(SqlDatabaseMetaDataRetriever.CreateTablesSql(connector))
                .Where(column => column.StartsWith("tblCons.", StringComparison.Ordinal)).Select(column => column["tblCons.".Length..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            DataColumn[] columns = rows.Columns.Cast<DataColumn>().Where(column => !Ignored.Contains(column.ColumnName) && (isLater || known.Contains(column.ColumnName)))
                .OrderBy(column => column.ColumnName.ToLowerInvariant(), StringComparer.Ordinal).ToArray();

            foreach (DataRow row in rows.Rows.Cast<DataRow>().OrderBy(row => Convert.ToString(row["ConstantID"], CultureInfo.InvariantCulture), StringComparer.Ordinal))
            {
                Add('r', "");
                foreach (DataColumn column in columns)
                {
                    string value = TextOf(row[column]);
                    // A column that a later version adds is empty in the lists that it finds, and must not change the hash.
                    if (value == null || (value == "0" && column.ColumnName.StartsWith("Inherit", StringComparison.OrdinalIgnoreCase))) continue;
                    Add('c', column.ColumnName.ToLowerInvariant());
                    Add('v', value);
                }
            }

            return Convert.ToHexString(hash.GetHashAndReset());

            // With its kind and length, so that no content can look like another structure.
            void Add(char kind, string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                hash.AppendData([(byte)kind, .. BitConverter.GetBytes(bytes.Length)]);
                hash.AppendData(bytes);
            }
        }

        // The servers have different types for yes and no.
        private static string TextOf(object value) => value switch
        {
            null or DBNull => null,
            bool yes => yes ? "1" : "0",
            string text => text,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };

        /// <summary>Compares a list with its mark, and the mark with what this computer knows. Does not change anything.</summary>
        /// <param name="known">As it was before the list was read: a save in this program can be faster, and the list would look older.</param>
        internal static State Check(IDatabaseConnector connector, SqlConnectionListMetaData metaData, ICryptographyProvider provider, SecureString key,
                                    DataTable rows, string loginMode, SqlListMemory.Entry known)
        {
            Mark mark = IsPossible(provider, key) ? Read(provider.Decrypt(metaData.Protected, key)) : null;
            if (mark == null && known == null) return new State(ConnectionListContent.NotMarked, "", null, false);

            string hash = HashOf(connector, rows, loginMode, metaData.ConfVersion);
            bool isAccepted = known?.AcceptedHash == hash;
            // Made with the key, but by a later version in another way.
            if (mark is { Hash: "" }) return new State(ConnectionListContent.NotMarked, hash, null, false);
            if (mark == null || mark.Hash != hash || mark.IsUnconfirmed)
                return new State(isAccepted ? ConnectionListContent.NotMarked : ConnectionListContent.Changed, hash, mark, false);

            bool isOlder = known is { ListId.Length: > 0 } && (known.ListId != mark.ListId || mark.Save < known.Save);
            return new State(isOlder ? ConnectionListContent.Changed : ConnectionListContent.Unchanged, hash, mark, isOlder);
        }

        /// <summary>The next mark of a list that is being saved, from what the server has really stored.</summary>
        /// <param name="current">The mark in the database, or null</param>
        /// <param name="loaded">The mark that the list had when it was loaded, for the case that the master password is another one now</param>
        internal static Mark Next(IDatabaseConnector connector, DbTransaction transaction, string loginMode, Mark current, Mark loaded, ConnectionListIdentity list, bool isUnconfirmed)
        {
            SqlListMemory.Entry known = SqlListMemory.Find(list);
            string id = new[] { current?.ListId, loaded?.ListId, known?.ListId }.FirstOrDefault(candidate => !string.IsNullOrEmpty(candidate)) ?? Guid.NewGuid().ToString("N");
            long save = Math.Max(current?.Save ?? 0, Math.Max(loaded?.Save ?? 0, known?.ListId == id ? known.Save : 0)) + 1;
            DataTable rows = new SqlDataProvider(connector).Load(transaction);
            return new Mark(HashOf(connector, rows, loginMode, SqlDatabaseVersionVerifier.CurrentVersion), id, save, isUnconfirmed);
        }

        /// <summary>
        /// Runs a change of the stored list that is not a save, under the lock, and gives the list a new mark if it had one. A list
        /// that did not fit its mark before does not get a valid one.
        /// </summary>
        /// <param name="key">The master password. Only needed if the list has a mark.</param>
        /// <param name="loginMode">Reads the setting, before and after the change.</param>
        internal static void KeepMark(IDatabaseConnector connector, DbTransaction transaction, SecureString key, Func<string> loginMode, Action change)
        {
            SqlConnectionListMetaData metaData = SqlDatabaseMetaDataRetriever.ReadMetaData(connector, transaction);
            ICryptographyProvider provider = metaData == null ? null : SqlCryptographyProvider.For(metaData);
            Mark before = null;
            bool isUnconfirmed = false;
            if (provider is SqlCryptographyProvider && !SqlCryptographyProvider.IsKeyOf(metaData, provider, new RootNodeInfo(RootNodeType.Connection).DefaultPassword.ConvertToSecureString()))
            {
                if (key == null || !SqlCryptographyProvider.IsKeyOf(metaData, provider, key))
                    throw new MasterPasswordRequiredException(Resources.Language.Language.ErrorSqlMasterPasswordSetByOther);
                before = Read(provider.Decrypt(metaData.Protected, key));
                if (before != null)
                {
                    DataTable rows = new SqlDataProvider(connector).Load(transaction);
                    isUnconfirmed = before.IsUnconfirmed || before.Hash != HashOf(connector, rows, loginMode(), metaData.ConfVersion);
                }
            }

            change();
            if (before == null) return;
            WriteValue(connector, transaction, provider, key, Next(connector, transaction, loginMode(), before, null, ConnectionListIdentity.ForDatabase(), isUnconfirmed));
        }

        /// <summary>The user trusts the list as it was read. Everybody else gets a valid mark, if this user may write one.</summary>
        internal static void Accept(State state, SecureString key, string loginMode, ConnectionListIdentity list)
        {
            if (state.IsOlder)
            {
                SqlListMemory.GoBack(list, state.Mark.ListId, state.Mark.Save);
                return;
            }

            bool isDone = false;
            try
            {
                using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
                connector.Connect();
                SqlConnectionListMetaData metaData = ConnectionListLock.RetryAfterDeadlock(() => SqlDatabaseMetaDataRetriever.ReadMetaData(connector));
                if (metaData == null || !IsPossible(SqlCryptographyProvider.For(metaData), key))
                {
                    // It cannot have a mark, so there is nothing to compare it with any more.
                    SqlListMemory.Forget(list);
                    return;
                }

                if (!Properties.OptionsDBsPage.Default.SQLReadOnly && SqlDatabaseVersionVerifier.IsCurrent(metaData.ConfVersion))
                {
                    Mark written = null;
                    ConnectionListLock.Run(connector, transaction => written = Confirm(connector, transaction, state.Hash, key, loginMode, list));
                    if (written != null) SqlListMemory.Remember(list, written.ListId, written.Save);
                    // If somebody has saved meanwhile, the list is another one, and is looked at anew when it is loaded.
                    isDone = true;
                }
            }
            catch (Exception ex) when (ex is DbException or TimeoutException or InvalidOperationException or EncryptionException)
            {
                Runtime.MessageCollector.AddExceptionMessage("The connection list in the database could not be marked as trusted", ex, MessageClass.WarningMsg);
            }

            if (!isDone) SqlListMemory.AcceptContent(list, state.Hash);
        }

        private static Mark Confirm(IDatabaseConnector connector, DbTransaction transaction, string expectedHash, SecureString key, string loginMode, ConnectionListIdentity list)
        {
            SqlConnectionListMetaData metaData = SqlDatabaseMetaDataRetriever.ReadMetaData(connector, transaction);
            ICryptographyProvider provider = SqlCryptographyProvider.For(metaData);
            if (!SqlCryptographyProvider.IsKeyOf(metaData, provider, key)) return null;
            if (SqlDatabaseVersionVerifier.HasPersonalLogins(metaData.ConfVersion) != (loginMode != null)) return null;

            Mark next = Next(connector, transaction, loginMode, Read(provider.Decrypt(metaData.Protected, key)), null, list, false);
            if (next.Hash != expectedHash) return null;
            WriteValue(connector, transaction, provider, key, next);
            // So that the other clients load the list again.
            SqlConnectionsSaver.UpdateUpdatesTable(connector, transaction);
            return next;
        }

        private static void WriteValue(IDatabaseConnector connector, DbTransaction transaction, ICryptographyProvider provider, SecureString key, Mark mark)
        {
            using DbCommand command = connector.ParameterizedCommand("UPDATE tblRoot SET Protected = @Protected",
                ("@Protected", provider.Encrypt(XmlConnectionsDecryptor.ProtectedMarker + Write(mark), key)));
            command.Transaction = transaction;
            command.ExecuteNonQuery();
        }
    }
}
