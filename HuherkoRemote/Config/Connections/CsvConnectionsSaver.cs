using System;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    public class CsvConnectionsSaver : ISaver<ConnectionTreeModel>
    {
        private readonly string _connectionFileName;
        private readonly SaveFilter _saveFilter;

        public CsvConnectionsSaver(string connectionFileName, SaveFilter saveFilter)
        {
            if (string.IsNullOrEmpty(connectionFileName))
                throw new ArgumentException($"Argument '{nameof(connectionFileName)}' cannot be null or empty");
            if (saveFilter == null)
                throw new ArgumentNullException(nameof(saveFilter));

            _connectionFileName = connectionFileName;
            _saveFilter = saveFilter;
        }

        public void Save(ConnectionTreeModel connectionTreeModel, string propertyNameTrigger = "")
        {
            CsvConnectionsSerializerNativeFormat csvConnectionsSerializer =
                new(_saveFilter, Runtime.CredentialProviderCatalog);
            FileDataProvider dataProvider = new(_connectionFileName);
            string csvContent = csvConnectionsSerializer.Serialize(connectionTreeModel);
            dataProvider.Save(csvContent);
        }
    }
}