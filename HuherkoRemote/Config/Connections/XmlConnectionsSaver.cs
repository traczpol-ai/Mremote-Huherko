using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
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
        // Two threads can save the same list. Only the check and the write belong together; messages would wait for the main window.
        private static readonly object WriteLock = new();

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

        /// <summary>
        /// Whether the list belongs to this file from now on. If another program has changed the file since the list was read from
        /// it, it is not written and <see cref="ConnectionsFileChangedException"/> is thrown.
        /// </summary>
        internal bool IsOpenFile { get; init; }

        public void Save(ConnectionTreeModel connectionTreeModel, string propertyNameTrigger = "")
        {
            if (IsOpenFile) RefuseIfChanged(connectionTreeModel);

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

            FileDataProviderWithRollingBackup fileDataProvider = new(_connectionFileName, BackupFiles.IsDue(_reason))
            {
                Write = IsOpenFile ? content => WriteOpenFile(connectionTreeModel, content) : null
            };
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

        private void RefuseIfChanged(ConnectionTreeModel connections)
        {
            ConnectionsFileVersion known, current;
            lock (WriteLock)
            {
                known = connections.FileVersion;
                current = FindChange(connections);
            }

            if (current == null) return;

            using SecureString password = connections.RootNodes.OfType<RootNodeInfo>().First().PasswordString.ConvertToSecureString();
            // Another program often only saves the same again, for example when it closes.
            if (!known.HasSameConnections(current, password))
                throw new ConnectionsFileChangedException(_connectionFileName, current);
            lock (WriteLock)
                if (ReferenceEquals(connections.FileVersion, known)) connections.FileVersion = current;
        }

        private ConnectionsFileVersion FindChange(ConnectionTreeModel connections)
        {
            ConnectionsFileVersion known = connections.FileVersion;
            if (known == null || !known.IsOf(_connectionFileName)) return null;
            // A file that is gone has nothing that could be lost.
            return ConnectionsFileVersion.Read(_connectionFileName) is { } current && !known.HasSameBytes(current) ? current : null;
        }

        private void WriteOpenFile(ConnectionTreeModel connections, string content)
        {
            string replacedPath = $"{Path.GetFullPath(_connectionFileName)}.{Guid.NewGuid():N}.tmp";
            ConnectionsFileVersion known;
            lock (WriteLock)
            {
                if (FindChange(connections) is { } current) throw new ConnectionsFileChangedException(_connectionFileName, current);
                known = connections.FileVersion;
                AtomicFile.WriteAllText(_connectionFileName, content, replacedPath);
                connections.FileVersion = new ConnectionsFileVersion(_connectionFileName, Encoding.UTF8.GetBytes(content));
            }

            KeepIfAnother(replacedPath, known);
        }

        // Another program can have written the file between the check and the write.
        private void KeepIfAnother(string replacedPath, ConnectionsFileVersion known)
        {
            try
            {
                if (ConnectionsFileVersion.Read(replacedPath) is not { } replaced) return;
                if (known != null && known.IsOf(_connectionFileName) && !known.HasSameBytes(replaced))
                    ConnectionsFileConflict.Report(ConnectionsFileConflict.KeepOther(replaced, _connectionFileName), false);
                File.Delete(replacedPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The list itself is saved.
                Runtime.MessageCollector.AddExceptionMessage($"{replacedPath} could not be deleted", ex, MessageClass.WarningMsg);
            }
        }
    }
}