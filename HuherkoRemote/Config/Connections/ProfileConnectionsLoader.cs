using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Connection;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Connections
{
    /// <param name="dataProvider">Reads the connections from the profile.</param>
    /// <param name="authenticationRequestor">
    /// Asks for the password the connections themselves are protected with, which is not the password
    /// of the profile. Null asks with the password dialog.
    /// </param>
    [SupportedOSPlatform("windows")]
    internal sealed class ProfileConnectionsLoader(
        IConnectionProfileDataProvider dataProvider,
        Func<Optional<SecureString>>? authenticationRequestor = null) : IConnectionsLoader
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
            ConnectionTreeModel connections = new XmlConnectionsDeserializer(authenticationRequestor ?? PromptForPassword).Deserialize(serializedConnections)
                ?? throw new EncryptionException("The connections in the profile are protected with a password.");
            ConnectionListTrust.Confirm(connections.RootNodes.OfType<RootNodeInfo>().First(), Language.Connections, null);
            return connections;
        }

        // Named after the connections, so it is not mistaken for the prompt for the profile password.
        private static Optional<SecureString> PromptForPassword() =>
            MiscTools.PasswordDialog(Language.Connections, false);
    }
}
