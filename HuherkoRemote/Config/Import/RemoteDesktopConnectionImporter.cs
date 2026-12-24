using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Container;


namespace HuherkoRemote.Config.Import
{
    [SupportedOSPlatform("windows")]
    public class RemoteDesktopConnectionImporter : IConnectionImporter<string>
    {
        public void Import(string fileName, ContainerInfo destinationContainer)
        {
            FileDataProvider dataProvider = new(fileName);
            string content = dataProvider.Load();

            RemoteDesktopConnectionDeserializer deserializer = new();
            Tree.ConnectionTreeModel connectionTreeModel = deserializer.Deserialize(content);

            Connection.ConnectionInfo importedConnection = connectionTreeModel.RootNodes.First().Children.First();

            if (importedConnection == null) return;
            importedConnection.Name = Path.GetFileNameWithoutExtension(fileName);
            destinationContainer.AddChild(importedConnection);
        }
    }
}