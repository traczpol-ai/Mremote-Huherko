using System;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Connection;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Properties;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    public class XmlConnectionsSaver : ISaver<ConnectionTreeModel>
    {
        private readonly string _connectionFileName;
        private readonly SaveFilter _saveFilter;
        private readonly ConnectionsSaveReason _reason;

        public XmlConnectionsSaver(string connectionFileName, SaveFilter saveFilter, ConnectionsSaveReason reason = ConnectionsSaveReason.Save)
        {
            if (string.IsNullOrEmpty(connectionFileName))
                throw new ArgumentException($"Argument '{nameof(connectionFileName)}' cannot be null or empty");
            _connectionFileName = connectionFileName;
            _saveFilter = saveFilter ?? throw new ArgumentNullException(nameof(saveFilter));
            _reason = reason;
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

            FileDataProviderWithRollingBackup fileDataProvider = new(_connectionFileName, BackupFiles.IsDue(_reason));
            fileDataProvider.Save(xml);
            if (cryptographyProvider is DpapiCryptographyProvider || rootNode.PasswordString != rootNode.DefaultPassword)
                ConnectionListTrust.Remember(_connectionFileName);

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