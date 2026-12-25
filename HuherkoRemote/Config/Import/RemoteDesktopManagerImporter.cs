#region

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv.RemoteDesktopManager;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

#endregion

namespace HuherkoRemote.Config.Import
{
    [SupportedOSPlatform("windows")]
    public class RemoteDesktopManagerImporter : IConnectionImporter<string>
    {
        private const int MostEntriesShown = 20;

        public void Import(string filePath, ContainerInfo destinationContainer)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"Unable to import file. File path is null.");
                return;
            }

            if (!File.Exists(filePath))
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"Unable to import file. File does not exist. Path: {filePath}");

            FileDataProvider dataProvider = new(filePath);
            string csvString = dataProvider.Load();

            if (!string.IsNullOrEmpty(csvString))
            {
                CsvConnectionsDeserializerRdmFormat csvDeserializer = new();
                Tree.ConnectionTreeModel connectionTreeModel = csvDeserializer.Deserialize(csvString);

                ContainerInfo rootContainer = new() { Name = Path.GetFileNameWithoutExtension(filePath) };
                rootContainer.AddChildRange(connectionTreeModel.RootNodes);
                destinationContainer.AddChild(rootContainer);

                ReportSkippedEntries(csvDeserializer.SkippedEntries);
            }
            else
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, "Unable to import file. File is empty.");
                return;
            }
        }

        private static void ReportSkippedEntries(IReadOnlyList<string> skippedEntries)
        {
            if (skippedEntries.Count == 0) return;

            IEnumerable<string> shown = skippedEntries.Take(MostEntriesShown);
            if (skippedEntries.Count > MostEntriesShown) shown = shown.Append("...");
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                string.Format(Language.RdmImportEntriesSkipped, skippedEntries.Count) +
                Environment.NewLine + string.Join(Environment.NewLine, shown));
        }
    }
}