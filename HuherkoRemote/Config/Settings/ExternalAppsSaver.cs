using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Xml;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.Settings
{
    [SupportedOSPlatform("windows")]
    public class ExternalAppsSaver
    {
        private readonly string _path;
        private readonly ExternalToolsService _service;

        public ExternalAppsSaver() : this(Path.Combine(SettingsFileInfo.SettingsPath, SettingsFileInfo.ExtAppsFilesName), Runtime.ExternalToolsService)
        {
        }

        internal ExternalAppsSaver(string path, ExternalToolsService service)
        {
            _path = path;
            _service = service;
        }

        public void Save(IEnumerable<ExternalTool> externalTools)
        {
            try
            {
                ExternalTool[] tools = externalTools.ToArray();
                string content = Serialize(tools);

                if (_service.UnreadableFile != null)
                {
                    // The list is empty because the file could not be read, not because the tools were deleted.
                    if (tools.Length == 0) return;

                    KeepUnreadableFile();
                }

                AtomicFile.WriteAllText(_path, content);
                _service.UnreadableFile = null;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("SaveExternalAppsToXML failed", ex);
            }
        }

        // Throws when the file cannot be renamed, and then it is not overwritten either.
        private void KeepUnreadableFile()
        {
            if (!File.Exists(_path)) return;

            string keptPath = $"{_path}.{DateTime.Now:yyyyMMdd-HHmmssffff}.damaged";
            File.Move(_path, keptPath);
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.ExternalToolsFileKept, keptPath));
        }

        private static string Serialize(IEnumerable<ExternalTool> externalTools)
        {
            using Utf8StringWriter text = new();
            using (XmlWriter xmlWriter = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, IndentChars = "    " }))
            {
                xmlWriter.WriteStartDocument();
                xmlWriter.WriteStartElement("Apps");

                foreach (ExternalTool extA in externalTools)
                {
                    xmlWriter.WriteStartElement("App");
                    xmlWriter.WriteAttributeString("DisplayName", "", extA.DisplayName);
                    xmlWriter.WriteAttributeString("Category", "", extA.Category);
                    xmlWriter.WriteAttributeString("FileName", "", extA.FileName);
                    xmlWriter.WriteAttributeString("Arguments", "", extA.Arguments);
                    xmlWriter.WriteAttributeString("WorkingDir", "", extA.WorkingDir);
                    xmlWriter.WriteAttributeString("WaitForExit", "", Convert.ToString(extA.WaitForExit));
                    xmlWriter.WriteAttributeString("TryToIntegrate", "", Convert.ToString(extA.TryIntegrate));
                    xmlWriter.WriteAttributeString("RunElevated", "", Convert.ToString(extA.RunElevated));
                    xmlWriter.WriteAttributeString("ShowOnToolbar", "", Convert.ToString(extA.ShowOnToolbar));
                    xmlWriter.WriteEndElement();
                }

                xmlWriter.WriteEndElement();
                xmlWriter.WriteEndDocument();
            }

            return text.ToString();
        }

        // The declaration names the encoding of the writer, and the file is written as UTF-8.
        private sealed class Utf8StringWriter : StringWriter
        {
            public override Encoding Encoding => Encoding.UTF8;
        }
    }
}
