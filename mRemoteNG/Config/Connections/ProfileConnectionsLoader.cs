using System.Runtime.Versioning;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Config.UserProfiles;
using mRemoteNG.Security;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;

namespace mRemoteNG.Config.Connections
{
    [SupportedOSPlatform("windows")]
    internal sealed class ProfileConnectionsLoader(IConnectionProfileDataProvider dataProvider) : IConnectionsLoader
    {
        public ConnectionTreeModel Load()
        {
            string serializedConnections = dataProvider.Load();
            if (string.IsNullOrEmpty(serializedConnections))
            {
                ConnectionTreeModel model = new();
                model.AddRootNode(new RootNodeInfo(RootNodeType.Connection));
                return model;
            }
            // Not null: the caller would offer to create new connections, over the ones in the profile.
            return new XmlConnectionsDeserializer().Deserialize(serializedConnections)
                ?? throw new EncryptionException("The connections in the profile are protected with a password.");
        }
    }
}
