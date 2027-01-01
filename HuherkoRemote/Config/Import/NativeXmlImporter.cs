using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree.Root;


namespace HuherkoRemote.Config.Import
{
    [SupportedOSPlatform("windows")]
    // ReSharper disable once InconsistentNaming
    public class NativeXmlImporter(Func<Optional<SecureString>>? authenticationRequestor = null) : IConnectionImporter<string>
    {
        public void Import(string fileName, ContainerInfo destinationContainer)
        {
            if (fileName == null)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, "Unable to import file. File path is null.");
                return;
            }

            // Not loaded any further: the data provider creates a file that is missing.
            if (!File.Exists(fileName))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg,
                                                    $"Unable to import file. File does not exist. Path: {fileName}");
                return;
            }

            FileDataProvider dataProvider = new(fileName);
            string xmlString = dataProvider.Load();
            if (string.IsNullOrEmpty(xmlString))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg,
                                                    $"Unable to import file. File is empty or could not be read. Path: {fileName}");
                return;
            }

            bool passwordGiven = false;
            XmlConnectionsDeserializer xmlConnectionsDeserializer = new(() =>
            {
                Optional<SecureString> password = authenticationRequestor != null
                    ? authenticationRequestor()
                    : MiscTools.PasswordDialog(Path.GetFileName(fileName), false);
                passwordGiven = password.Any(value => value.Length > 0);
                return password;
            });
            Tree.ConnectionTreeModel connectionTreeModel = xmlConnectionsDeserializer.Deserialize(xmlString, true);

            // Nothing is loaded without the right password. Not giving one is not an error.
            if (connectionTreeModel == null)
            {
                if (passwordGiven)
                    Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg,
                                                        $"Unable to import file. The password is not correct. Path: {fileName}");
                else
                    Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                                                        $"Import cancelled. No password was entered. Path: {fileName}");
                return;
            }

            if (!ConnectionListTrust.AllowImport(connectionTreeModel.RootNodes.OfType<RootNodeInfo>().First(), Path.GetFileName(fileName)))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Import cancelled, because the file was changed. Path: {fileName}");
                return;
            }

            ContainerInfo rootImportContainer = new() { Name = Path.GetFileNameWithoutExtension(fileName)};
            rootImportContainer.AddChildRange(connectionTreeModel.RootNodes.First().Children.ToArray());
            destinationContainer.AddChild(rootImportContainer);
        }
    }
}