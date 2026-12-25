using System;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    internal sealed class ProfileConnectionsSaver(
        IConnectionProfileDataProvider dataProvider,
        SaveFilter saveFilter) : ISaver<ConnectionTreeModel>
    {
        public void Save(ConnectionTreeModel connectionTreeModel, string propertyNameTrigger = "")
        {
            XmlConnectionSerializerFactory serializerFactory = new();
            string xml = serializerFactory.Build(
                // The current format of a connections file, but never DPAPI, which is an option for the file only.
                new CryptoProviderFactory(Properties.OptionsSecurityPage.Default.EncryptionEngine, Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode)
                    .BuildWithKeyDerivedOnce(DerivedKeyCryptographyProvider.NewSalt(), DerivedKeyCryptographyProvider.DefaultIterations),
                connectionTreeModel,
                saveFilter,
                Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile)
                .Serialize(connectionTreeModel.RootNodes[0]);

            // Refuse to overwrite the profile store with an empty document. The profile
            // store has no rolling backup, so an empty write destroys the connections
            // outright. An empty result indicates a serialization failure.
            if (string.IsNullOrWhiteSpace(xml))
                throw new InvalidOperationException("Connection serialization produced no output; refusing to overwrite the profile connection store");

            dataProvider.Save(xml);
        }
    }
}
