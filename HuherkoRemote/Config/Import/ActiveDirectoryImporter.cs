using System;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Container;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.Import
{
    [SupportedOSPlatform("windows")]
    public class ActiveDirectoryImporter : IConnectionImporter<string>
    {
        public void Import(string ldapPath, ContainerInfo destinationContainer)
        {
            Import(ldapPath, destinationContainer, false);
        }

        public static void Import(string ldapPath, ContainerInfo destinationContainer, bool importSubOu)
        {
            try
            {
                ldapPath.ThrowIfNullOrEmpty(nameof(ldapPath));
                ActiveDirectoryDeserializer deserializer = new(ldapPath, importSubOu);
                Tree.ConnectionTreeModel connectionTreeModel = deserializer.Deserialize();
                ContainerInfo importedRootNode = connectionTreeModel.RootNodes.First();
                if (importedRootNode == null) return;
                Connection.ConnectionInfo[] childrenToAdd = importedRootNode.Children.ToArray();
                destinationContainer.AddChildRange(childrenToAdd);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Config.Import.ActiveDirectory.Import() failed.", ex);
            }
        }
    }
}