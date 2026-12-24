using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml
{
    [SupportedOSPlatform("windows")]
    public class XmlConnectionSerializerFactory
    {
        public ISerializer<ConnectionInfo, string> Build(
            ICryptographyProvider cryptographyProvider,
            ConnectionTreeModel connectionTreeModel,
            SaveFilter? saveFilter = null,
            bool useFullEncryption = false)
        {
            System.Security.SecureString encryptionKey = connectionTreeModel
                .RootNodes.OfType<RootNodeInfo>()
                .First().PasswordString
                .ConvertToSecureString();

            XmlConnectionNodeSerializer29 connectionNodeSerializer = BuildNodeSerializer(
                cryptographyProvider,
                encryptionKey,
                saveFilter ?? new SaveFilter());

            return new XmlConnectionsSerializer(cryptographyProvider, connectionNodeSerializer)
            {
                UseFullEncryption = useFullEncryption
            };
        }

        /// <summary>
        /// The node serializer, and with it the file format, that goes with a provider: 3.0 when the
        /// key is derived once for the file, 2.9 otherwise, as in the user profile store.
        /// </summary>
        internal static XmlConnectionNodeSerializer29 BuildNodeSerializer(
            ICryptographyProvider cryptographyProvider,
            System.Security.SecureString encryptionKey,
            SaveFilter saveFilter) =>
            cryptographyProvider is DerivedKeyCryptographyProvider
                ? new XmlConnectionNodeSerializer30(cryptographyProvider, encryptionKey, saveFilter)
                : new XmlConnectionNodeSerializer29(cryptographyProvider, encryptionKey, saveFilter);
    }
}
