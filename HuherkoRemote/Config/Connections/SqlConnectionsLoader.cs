using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Threading;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Container;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Authentication;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    public class SqlConnectionsLoader(
        IDeserializer<string, IEnumerable<LocalConnectionPropertiesModel>> localConnectionPropertiesDeserializer,
        IDataProvider<string> dataProvider) : IConnectionsLoader
    {
        private const int MaxAttempts = 5;

        private static string _reportedSecrets = "";

        private readonly IDeserializer<string, IEnumerable<LocalConnectionPropertiesModel>> _localConnectionPropertiesDeserializer = localConnectionPropertiesDeserializer.ThrowIfNull(nameof(localConnectionPropertiesDeserializer));

        private readonly IDataProvider<string> _dataProvider = dataProvider.ThrowIfNull(nameof(dataProvider));

        internal Func<Optional<SecureString>> AuthenticationRequestor { get; init; } = () => MiscTools.PasswordDialog("", false);

        public ConnectionTreeModel Load()
        {
            using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
            SqlDataProvider dataProvider = new(connector);
            SqlDatabaseMetaDataRetriever metaDataRetriever = new();
            SqlDatabaseVersionVerifier databaseVersionVerifier = new(connector);
            SqlConnectionListMetaData metaData = metaDataRetriever.GetDatabaseMetaData(connector) ?? metaDataRetriever.WriteFirstMetaData(connector);

            // Without this the caller sees a bare NullReferenceException from GetDecryptionKey.
            if (metaData == null)
                throw new InvalidOperationException("Could not read the connection list metadata from the database");

            SecureString decryptionKey = KeyFor(metaData, null);
            databaseVersionVerifier.VerifyDatabaseVersion(metaData.ConfVersion);

            string personalLoginsDatabaseId = SqlPersonalLogins.ReadDatabaseId(connector);
            System.Data.DataTable dataTable;
            for (int attempt = 1; ; attempt++)
            {
                dataTable = dataProvider.Load();

                // Another client may have changed the encryption or the master password before the connections were read.
                SqlConnectionListMetaData after = metaDataRetriever.GetDatabaseMetaData(connector);
                if (after == null || after.Protected == metaData.Protected)
                    break;
                bool isSameKey = after.KdfAlgorithm == metaData.KdfAlgorithm && after.KdfSalt == metaData.KdfSalt && after.KdfIterations == metaData.KdfIterations
                                 && SqlCryptographyProvider.IsKeyOf(after, SqlCryptographyProvider.For(after), decryptionKey);
                metaData = after;
                if (isSameKey)
                    break;
                if (attempt == MaxAttempts)
                    throw new TimeoutException(Language.ErrorDatabaseSetupLocked);
                decryptionKey = KeyFor(metaData, decryptionKey);
            }

            DataTableDeserializer deserializer = new(SqlCryptographyProvider.For(metaData), decryptionKey, personalLoginsDatabaseId);
            ConnectionTreeModel connectionTree = deserializer.Deserialize(dataTable);
            ReportUnreadableSecrets(deserializer.UnreadableSecrets);
            ApplyLocalConnectionProperties(connectionTree.RootNodes.First(i => i is RootNodeInfo));
            if (personalLoginsDatabaseId != null)
                PersonalLogins.ForgetMissing(connectionTree.RootNodes.OfType<RootNodeInfo>().First());
            DefaultKeyWarning.ForDatabase(connectionTree, App.Runtime.MessageCollector);
            return connectionTree;
        }

        private SecureString KeyFor(SqlConnectionListMetaData metaData, SecureString lastKey)
        {
            Optional<SecureString> decryptionKey = GetDecryptionKey(metaData, AuthenticationRequestor, lastKey);
            return decryptionKey.Any() ? decryptionKey.First() : throw new Exception("Could not load SQL connections");
        }

        /// <param name="lastKey">Tried before anybody is asked, or null.</param>
        internal static Optional<SecureString> GetDecryptionKey(SqlConnectionListMetaData metaData,
                                                                Func<Optional<SecureString>> authenticationRequestor,
                                                                SecureString lastKey = null)
        {
            ICryptographyProvider cryptographyProvider = SqlCryptographyProvider.For(metaData);
            if (lastKey != null && SqlCryptographyProvider.IsKeyOf(metaData, cryptographyProvider, lastKey))
                return lastKey;

            string cipherText = metaData.Protected;
            PasswordAuthenticator authenticator = new(cryptographyProvider, cipherText, authenticationRequestor, XmlConnectionsDecryptor.IsProtectionMarker);
            bool authenticated = authenticator.Authenticate(new RootNodeInfo(RootNodeType.Connection).DefaultPassword.ConvertToSecureString());

            return authenticated ? authenticator.LastAuthenticatedPassword : Optional<SecureString>.Empty;
        }

        /// <summary>Only once for the same connections, because the list is loaded again after each change of another user.</summary>
        private static void ReportUnreadableSecrets(IReadOnlyCollection<(string Connection, string Column)> secrets)
        {
            string names = string.Join(Environment.NewLine, secrets.Select(secret => $"{secret.Connection} ({secret.Column})"));
            if (Interlocked.Exchange(ref _reportedSecrets, names) == names || names.Length == 0) return;

            App.Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, string.Format(Language.ErrorSqlPasswordsUnreadable, names));
        }

        private void ApplyLocalConnectionProperties(ContainerInfo rootNode)
        {
            string localPropertiesXml = _dataProvider.Load();
            IEnumerable<LocalConnectionPropertiesModel> localConnectionProperties = _localConnectionPropertiesDeserializer.Deserialize(localPropertiesXml);

            rootNode
                .GetRecursiveChildList()
                .Join(localConnectionProperties,
                      con => con.ConstantID,
                      locals => locals.ConnectionId,
                      (con, locals) => new {Connection = con, LocalProperties = locals})
                .ForEach(x =>
                {
                    x.Connection.PleaseConnect = x.LocalProperties.Connected;
                    x.Connection.Favorite = x.LocalProperties.Favorite;
                    if (x.Connection is ContainerInfo container)
                        container.IsExpanded = x.LocalProperties.Expanded;
                });
        }
    }
}