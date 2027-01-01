#region

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Xml;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv.RemoteDesktopManager;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;

#endregion

namespace HuherkoRemote.Config.Import
{
    /// <summary>Imports an export of Remote Desktop Manager, as .rdm, .xml or .csv, into a new folder named after the file.</summary>
    [SupportedOSPlatform("windows")]
    public class RemoteDesktopManagerImporter : IConnectionImporter<string>
    {
        private const int MostEntriesShown = 20;

        // Thousands of entries with their icons need far less.
        internal const long MaxFileBytes = 100 * 1024 * 1024;

        public void Import(string filePath, ContainerInfo destinationContainer)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"Unable to import file. File path is null.");
                return;
            }

            if (!File.Exists(filePath))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"Unable to import file. File does not exist. Path: {filePath}");
                return;
            }

            ContainerInfo importedFolder = IsXml(filePath) ? ReadXml(filePath) : ReadCsv(filePath);
            if (importedFolder == null) return;
            importedFolder.Name = Path.GetFileNameWithoutExtension(filePath);
            destinationContainer.AddChild(importedFolder);
        }

        // A CSV export in the same menu could have any name. What is called .rdm and is no XML is encrypted, and refused as such.
        private static bool IsXml(string filePath)
        {
            if (Path.GetExtension(filePath).Equals(".rdm", StringComparison.OrdinalIgnoreCase)) return true;

            using StreamReader reader = new(filePath);
            int first;
            do first = reader.Read();
            while (first >= 0 && char.IsWhiteSpace((char)first));
            return first == '<';
        }

        /// <summary>Whether an .xml file is an export of Remote Desktop Manager and not one of this program.</summary>
        internal static bool IsXmlExport(string filePath)
        {
            try
            {
                return RemoteDesktopManagerDeserializer.IsRootName(SecureXmlHelper.ReadRootName(filePath));
            }
            catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException)
            {
                // The other importer says what is wrong.
                return false;
            }
        }

        private static ContainerInfo ReadXml(string filePath)
        {
            if (new FileInfo(filePath).Length > MaxFileBytes)
                throw new FileFormatException(string.Format(Language.RdmImportTooLarge, Path.GetFileName(filePath), MaxFileBytes / (1024 * 1024)));

            RemoteDesktopManagerDeserializer deserializer = new();
            ContainerInfo folder;
            try
            {
                folder = deserializer.Deserialize(SecureXmlHelper.LoadXmlFromFile(filePath));
            }
            catch (XmlException ex)
            {
                throw new FileFormatException($"{Language.RdmImportNotAnExport} {ex.Message}", ex);
            }

            ReportSkippedEntries(deserializer.SkippedEntries);
            if (deserializer.PasswordsNotImported > 0)
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.RdmImportPasswordsSkipped, deserializer.PasswordsNotImported));
            return folder;
        }

        private static ContainerInfo ReadCsv(string filePath)
        {
            string csvString = new FileDataProvider(filePath).Load();
            if (string.IsNullOrEmpty(csvString))
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, "Unable to import file. File is empty.");
                return null;
            }

            CsvConnectionsDeserializerRdmFormat csvDeserializer = new();
            ContainerInfo folder = new();
            folder.AddChildRange(csvDeserializer.Deserialize(csvString).RootNodes);
            ReportSkippedEntries(csvDeserializer.SkippedEntries);
            return folder;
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