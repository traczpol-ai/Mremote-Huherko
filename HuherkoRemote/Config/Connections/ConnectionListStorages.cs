using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>
    /// Saves a connections file with its first master password. The copy is the file as it was. If the new file cannot be read, the
    /// old one is put back.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ConnectionsFileStorage(string filePath) : IConnectionListStorage
    {
        public bool IsReadOnly
        {
            get
            {
                try
                {
                    using FileStream stream = new(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                    return false;
                }
                catch (UnauthorizedAccessException)
                {
                    return true;
                }
                catch (IOException)
                {
                    // Another program uses it now. Saving will say so.
                    return false;
                }
            }
        }

        public string Save(ConnectionTreeModel connections, SecureString masterPassword)
        {
            string copy = ConnectionsFileFormatCopy.Keep(filePath);

            // The user chose it before there had to be a master password. A file cannot have both.
            bool useDpapi = OptionsSecurityPage.Default.UseDpapiProtection;
            OptionsSecurityPage.Default.UseDpapiProtection = false;
            try
            {
                new XmlConnectionsSaver(filePath, new SaveFilter()) { IsOpenFile = true }.Save(connections);
                Verify(connections, masterPassword);
            }
            catch (ConnectionsFileChangedException)
            {
                // The file is not as it was read. Another program has just saved it, so nothing is put back.
                OptionsSecurityPage.Default.UseDpapiProtection = useDpapi;
                throw;
            }
            catch
            {
                OptionsSecurityPage.Default.UseDpapiProtection = useDpapi;
                File.Copy(copy, filePath, true);
                throw;
            }

            if (useDpapi) OptionsSecurityPage.Default.Save();
            // Whoever sets the password is told about the copy, also if it was made because of the format.
            FormatCopyNotice.Remove(copy);
            return copy;
        }

        private void Verify(ConnectionTreeModel expected, SecureString masterPassword)
        {
            ConnectionTreeModel saved = new XmlConnectionsDeserializer(() => masterPassword).Deserialize(File.ReadAllText(filePath), true);
            string[] passwords = Passwords(expected);
            if (saved == null || !MasterPasswordGate.HasPassword(MasterPasswordGate.RootOf(saved)) || !Passwords(saved).SequenceEqual(passwords))
                throw new IOException(Language.ErrorMasterPasswordNotVerified);
        }

        // What is inherited is not written to the file.
        private static string[] Passwords(ConnectionTreeModel connections) =>
            MasterPasswordGate.RootOf(connections).GetRecursiveChildList().SelectMany(connection => new[]
            {
                connection.ConstantID,
                connection.Inheritance.Password ? "" : connection.Password ?? "",
                connection.Inheritance.RDGatewayPassword ? "" : connection.RDGatewayPassword ?? "",
                connection.Inheritance.VNCProxyPassword ? "" : connection.VNCProxyPassword ?? "",
                connection.Inheritance.RDGatewayAccessToken ? "" : connection.RDGatewayAccessToken ?? ""
            }).ToArray();
    }

    /// <summary>
    /// Saves the list in the database with its first master password. The copy is a connections file on this computer, which has the
    /// new master password already.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class DatabaseStorage(ISaver<ConnectionTreeModel> saver, string copyFolder) : IConnectionListStorage
    {
        public bool IsReadOnly => OptionsDBsPage.Default.SQLReadOnly;

        public string Save(ConnectionTreeModel connections, SecureString masterPassword)
        {
            string copy = Path.Combine(copyFolder, $"database-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.xml");
            new XmlConnectionsSaver(copy, new SaveFilter()).Save(connections);

            try
            {
                saver.Save(connections);
            }
            catch (MasterPasswordRequiredException)
            {
                // Another user was faster. The list in the database is theirs.
                File.Delete(copy);
                throw;
            }

            // Saving reports some problems without an exception.
            using IDatabaseConnector connector = DatabaseConnectorFactory.DatabaseConnectorFromSettings();
            connector.Connect();
            SqlConnectionListMetaData metaData = SqlDatabaseMetaDataRetriever.ReadMetaData(connector);
            if (metaData == null || !SqlCryptographyProvider.IsKeyOf(metaData, SqlCryptographyProvider.For(metaData), masterPassword))
                throw new InvalidOperationException(Language.ErrorMasterPasswordNotVerified);
            return copy;
        }
    }
}
