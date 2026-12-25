#region

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tree;

#endregion

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv.RemoteDesktopManager
{
    [SupportedOSPlatform("windows")]
    /// <summary>
    ///     Import of connections from the Remote Desktop Manager (RDM) in a CSV file format
    /// </summary>
    public partial class CsvConnectionsDeserializerRdmFormat : IDeserializer<string, ConnectionTreeModel>
    {
        private readonly List<RemoteDesktopManagerConnectionInfo> _connectionTypes =
        [
            new(ProtocolType.RDP, "RDP (Microsoft Remote Desktop)", 3389, "Remote Desktop"),
            new(ProtocolType.SSH2, "SSH Shell", 22, "SSH")
        ];

        private readonly List<string> _skippedEntries = [];

        /// <summary>
        ///     The entries of the last file that could not be imported, each with the reason
        /// </summary>
        public IReadOnlyList<string> SkippedEntries => _skippedEntries;

        /// <summary>
        ///     Deserializes the CSV file into a <see cref="ConnectionTreeModel" />
        /// </summary>
        /// <param name="serializedData">Data from the CSV file</param>
        /// <returns></returns>
        /// <exception cref="FormatException">The text is not a CSV export of RDM.</exception>
        public ConnectionTreeModel Deserialize(string serializedData)
        {
            _skippedEntries.Clear();

            List<string[]> records = SemicolonSeparatedValues.Parse(serializedData, ',', out bool endsInQuotes);
            if (endsInQuotes) throw new FormatException(Language.RdmImportUnclosedQuote);

            string[] headers = records.Count == 0 ? [] : records[0].Select(header => header.Trim()).ToArray();
            foreach (string required in new[] { "Host", "ConnectionType" })
                if (!headers.Contains(required))
                    throw new FormatException(string.Format(Language.RdmImportMissingColumn, required));

            ContainerInfo root = new();
            ContainerInfo unsortedConnections = new() { Name = "Unsorted" };

            for (int recordNumber = 1; recordNumber < records.Count; recordNumber++)
            {
                (ConnectionInfo connection, string group) = ParseConnectionInfo(headers, records[recordNumber], recordNumber);
                if (connection == null) continue;

                string[] path = group.Split('\\', StringSplitOptions.RemoveEmptyEntries);
                ContainerInfo container = path.Length == 0 ? unsortedConnections : path.Aggregate(root, GetOrAddFolder);
                container.AddChild(connection);
            }

            ConnectionTreeModel connectionTreeModel = new();
            foreach (ContainerInfo folder in root.Children.Cast<ContainerInfo>().ToList())
            {
                root.RemoveChild(folder);
                connectionTreeModel.AddRootNode(folder);
            }

            if (unsortedConnections.HasChildren())
                connectionTreeModel.AddRootNode(unsortedConnections);

            return connectionTreeModel;
        }

        /// <summary>
        ///     Parses a record of the CSV file. A record that cannot be imported is added to
        ///     <see cref="SkippedEntries" />, and the returned connection is null.
        /// </summary>
        private (ConnectionInfo connection, string group) ParseConnectionInfo(string[] headers, string[] record, int recordNumber)
        {
            if (record.Length != headers.Length)
                return Skip(string.Empty, Language.RdmImportWrongFieldCount);

            string name = Field("Name");
            string host = Field("Host").Trim();
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                return Skip(name, string.Format(Language.RdmImportInvalidHost, host));

            string typeName = Field("ConnectionType").Trim();
            RemoteDesktopManagerConnectionInfo connectionType = _connectionTypes.FirstOrDefault(x => x.Name == typeName);
            if (connectionType == null)
                return Skip(name, string.Format(Language.RdmImportUnsupportedType, typeName));

            if (!int.TryParse(Field("Port"), out int port)) port = connectionType.Port;

            ConnectionInfo connectionInfo = new(Guid.NewGuid().ToString())
            {
                Name = name,
                Hostname = host,
                Port = port,
                Username = Field("CredentialUserName"),
                Password = Field("CredentialPassword"),
                Domain = Field("CredentialDomain"),
                Icon = connectionType.IconName,
                Description = Field("Description"),
                Protocol = connectionType.Protocol
            };

            return (connectionInfo, Field("Group"));

            string Field(string header)
            {
                int index = Array.IndexOf(headers, header);
                return index < 0 ? string.Empty : record[index];
            }

            // Only the name is shown: the other fields of the record may hold a password.
            (ConnectionInfo, string) Skip(string entryName, string reason)
            {
                string entry = string.IsNullOrEmpty(entryName) ? $"#{recordNumber}" : $"#{recordNumber} {entryName}";
                _skippedEntries.Add($"{entry}: {reason}");
                return (null, null);
            }
        }

        private static ContainerInfo GetOrAddFolder(ContainerInfo parent, string name)
        {
            ContainerInfo folder = parent.Children.OfType<ContainerInfo>().FirstOrDefault(x => x.Name == name);
            if (folder == null)
            {
                folder = new ContainerInfo { Name = name };
                parent.AddChild(folder);
            }

            return folder;
        }
    }

    /// <summary>
    ///     Record of supported connection types
    /// </summary>
    /// <param name="Protocol">Procotol</param>
    /// <param name="Name">Display Name</param>
    /// <param name="Port">Default Port</param>
    /// <param name="IconName">Icon Name</param>
    internal sealed record RemoteDesktopManagerConnectionInfo(ProtocolType Protocol, string Name, int Port, string IconName);
}