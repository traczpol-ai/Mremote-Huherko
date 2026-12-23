using System;
using System.Linq;
using mRemoteNG.App;
using mRemoteNG.Config.DataProviders;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Messages;
using mRemoteNG.Security;
using mRemoteNG.Security.Factories;
using mRemoteNG.Security.SymmetricEncryption;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;
using mRemoteNG.Properties;
using System.Runtime.Versioning;

namespace mRemoteNG.Config.Connections
{
    [SupportedOSPlatform("windows")]
    public class XmlConnectionsSaver : ISaver<ConnectionTreeModel>
    {
        private readonly string _connectionFileName;
        private readonly SaveFilter _saveFilter;

        public XmlConnectionsSaver(string connectionFileName, SaveFilter saveFilter)
        {
            if (string.IsNullOrEmpty(connectionFileName))
                throw new ArgumentException($"Argument '{nameof(connectionFileName)}' cannot be null or empty");
            _connectionFileName = connectionFileName;
            _saveFilter = saveFilter ?? throw new ArgumentNullException(nameof(saveFilter));
        }

        public void Save(ConnectionTreeModel connectionTreeModel, string propertyNameTrigger = "")
        {
            ICryptographyProvider cryptographyProvider = new ConnectionsFileCryptoProviderFactory().Build();
            // The derived key is zeroed once the file has been written.
            using IDisposable? derivedKey = cryptographyProvider as IDisposable;
            XmlConnectionSerializerFactory serializerFactory = new();

            Serializers.ISerializer<Connection.ConnectionInfo, string> xmlConnectionsSerializer = serializerFactory.Build(cryptographyProvider, connectionTreeModel, _saveFilter, Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile);

            // Comes first: a file is not moved to a newer format, and not overwritten at all, unless
            // the copy in its earlier format is there. Throws when it cannot be made.
            string formatCopy = ConnectionsFileFormatCopy.KeepIfUpgrading(_connectionFileName, xmlConnectionsSerializer.Version);

            RootNodeInfo rootNode = connectionTreeModel.RootNodes.OfType<RootNodeInfo>().First();
            string xml = xmlConnectionsSerializer.Serialize(rootNode);

            // Refuse to overwrite the connection file with an empty document. An empty
            // result indicates a serialization failure; writing it would destroy the file
            // (and rotate the last good backup out) while the save still reports success.
            if (string.IsNullOrWhiteSpace(xml))
                throw new InvalidOperationException($"Connection serialization produced no output; refusing to overwrite {_connectionFileName}");

            FileDataProviderWithRollingBackup fileDataProvider = new(_connectionFileName);
            fileDataProvider.Save(xml);

            // Only now: while saving fails, every autosave gets here with the same copy.
            if (formatCopy != null)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                    $"Kept a copy of {_connectionFileName} in its earlier format as {formatCopy}, because older versions of mRemoteNG cannot open the format it is saved in now", true);
                FormatCopyNotice.Add(formatCopy);
            }

            if (_saveFilter.SavePassword)
                DefaultKeyWarning.ForConnectionsFile(connectionTreeModel, cryptographyProvider is DpapiCryptographyProvider, Runtime.MessageCollector);
        }
    }
}