using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using mRemoteNG.App;
using mRemoteNG.Config.DataProviders;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Container;
using mRemoteNG.Messages;
using mRemoteNG.Tools;


namespace mRemoteNG.Config.Import
{
    [SupportedOSPlatform("windows")]
    // ReSharper disable once InconsistentNaming
    public class MRemoteNGXmlImporter(Func<Optional<SecureString>>? authenticationRequestor = null) : IConnectionImporter<string>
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

            ContainerInfo rootImportContainer = new() { Name = Path.GetFileNameWithoutExtension(fileName)};
            rootImportContainer.AddChildRange(connectionTreeModel.RootNodes.First().Children.ToArray());
            destinationContainer.AddChild(rootImportContainer);
        }
    }
}