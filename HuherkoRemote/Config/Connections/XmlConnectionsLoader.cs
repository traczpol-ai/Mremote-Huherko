using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using System;
using System.IO;
using System.Linq;
using System.Security;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    public class XmlConnectionsLoader : IConnectionsLoader
    {
        private readonly string _connectionFilePath;

        public XmlConnectionsLoader(string connectionFilePath)
        {
            if (string.IsNullOrEmpty(connectionFilePath))
                throw new ArgumentException($"{nameof(connectionFilePath)} cannot be null or empty");

            if (!File.Exists(connectionFilePath))
                throw new FileNotFoundException($"{connectionFilePath} does not exist");

            _connectionFilePath = connectionFilePath;
        }

        /// <summary>Asks for the password of the file.</summary>
        internal Func<Optional<SecureString>> AuthenticationRequestor { get; init; }

        public ConnectionTreeModel Load()
        {
            ConnectionsFileVersion version = ReadFile();
            XmlConnectionsDeserializer deserializer = new(AuthenticationRequestor ?? PromptForPassword);
            ConnectionTreeModel connectionTree = deserializer.Deserialize(version?.Text ?? "");
            if (connectionTree != null) connectionTree.FileVersion = version;
            if (connectionTree != null && ConnectionListTrust.Confirm(connectionTree.RootNodes.OfType<RootNodeInfo>().First(), Path.GetFileName(_connectionFilePath), _connectionFilePath))
                SaveWithNewMark(connectionTree);
            DefaultKeyWarning.ForConnectionsFile(connectionTree, deserializer.IsDpapiProtected, Runtime.MessageCollector);
            return connectionTree;
        }

        private ConnectionsFileVersion ReadFile()
        {
            try
            {
                return ConnectionsFileVersion.Read(_connectionFilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionStackTrace($"Failed to load file {_connectionFilePath}", ex);
                return null;
            }
        }

        // Otherwise the next start would ask again.
        private void SaveWithNewMark(ConnectionTreeModel connectionTree)
        {
            try
            {
                new XmlConnectionsSaver(_connectionFilePath, new SaveFilter()) { IsOpenFile = true }.Save(connectionTree);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage($"{_connectionFilePath} could not be saved", ex, MessageClass.WarningMsg);
            }
        }

        private Optional<SecureString> PromptForPassword()
        {
            Optional<SecureString> password = MiscTools.PasswordDialog(Path.GetFileName(_connectionFilePath), false);
            return password;
        }
    }
}