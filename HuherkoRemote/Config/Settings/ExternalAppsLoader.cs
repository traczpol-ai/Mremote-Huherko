using System;
using System.Collections.Generic;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.UI.Forms;
using System.IO;
using System.Xml;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Controls;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Settings
{
    [SupportedOSPlatform("windows")]
    public class ExternalAppsLoader
    {
        private readonly FrmMain _mainForm;
        private readonly MessageCollector _messageCollector;
        private readonly ExternalToolsToolStrip _externalToolsToolStrip;

        public ExternalAppsLoader(FrmMain mainForm, MessageCollector messageCollector, ExternalToolsToolStrip externalToolsToolStrip)
        {
            if (mainForm == null)
                throw new ArgumentNullException(nameof(mainForm));
            if (messageCollector == null)
                throw new ArgumentNullException(nameof(messageCollector));
            if (externalToolsToolStrip == null)
                throw new ArgumentNullException(nameof(externalToolsToolStrip));

            _mainForm = mainForm;
            _messageCollector = messageCollector;
            _externalToolsToolStrip = externalToolsToolStrip;
        }


        // Without the arguments, which can contain a password.
        internal static string LogText(ExternalTool tool) => $"Adding External App: {tool.DisplayName} {tool.FileName}";

        public void LoadExternalAppsFromXML()
        {
#if !PORTABLE
            string oldPath =
 Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SettingsFileInfo.DataFolderName, SettingsFileInfo.ExtAppsFilesName);
#endif
            string newPath = Path.Combine(SettingsFileInfo.SettingsPath, SettingsFileInfo.ExtAppsFilesName);
            string path = newPath;
#if !PORTABLE
            if (!File.Exists(newPath) && File.Exists(oldPath))
                path = oldPath;
#endif
            if (!File.Exists(path))
            {
                _messageCollector.AddMessage(MessageClass.WarningMsg, "Loading External Apps failed: Could not FIND file!");
                return;
            }

            _messageCollector.AddMessage(MessageClass.InformationMsg, $"Loading External Apps from: {path}", true);
            Load(path, Runtime.ExternalToolsService, _messageCollector);

            _externalToolsToolStrip.SwitchToolBarText(Properties.Settings.Default.ExtAppsTBShowText);
            _externalToolsToolStrip.AddExternalToolsToToolBar();
        }

        /// <summary>
        /// Adds the tools in the file to the service: all of them, or none when the file cannot be read.
        /// The service then remembers the file, so that saving does not replace it with an empty list.
        /// </summary>
        internal static void Load(string path, ExternalToolsService service, MessageCollector messageCollector)
        {
            List<ExternalTool> tools;
            try
            {
                tools = Read(path);
            }
            catch (Exception ex) when (ex is XmlException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                service.UnreadableFile = path;
                messageCollector.AddExceptionMessage(string.Format(Language.ExternalToolsFileUnreadable, path), ex, logOnly: false);
                return;
            }

            service.UnreadableFile = null;
            foreach (ExternalTool extA in tools)
            {
                messageCollector.AddMessage(MessageClass.InformationMsg,
                                             LogText(extA),
                                             true);
                service.ExternalTools.Add(extA);
            }
        }

        private static List<ExternalTool> Read(string path)
        {
            List<ExternalTool> tools = [];
            foreach (XmlElement xEl in SecureXmlHelper.LoadXmlFromFile(path).DocumentElement!.ChildNodes.OfType<XmlElement>())
            {
                ExternalTool extA = new()
                {
                    DisplayName = Required(xEl, "DisplayName"),
                    FileName = Required(xEl, "FileName"),
                    Arguments = Required(xEl, "Arguments")
                };

                if (xEl.HasAttribute("Category"))
                    extA.Category = xEl.GetAttribute("Category");

                // check before, since old save files won't have this set
                if (xEl.HasAttribute("WorkingDir"))
                    extA.WorkingDir = xEl.GetAttribute("WorkingDir");
                if (xEl.HasAttribute("RunElevated"))
                    extA.RunElevated = Flag(xEl, "RunElevated");
                if (xEl.HasAttribute("WaitForExit"))
                    extA.WaitForExit = Flag(xEl, "WaitForExit");
                if (xEl.HasAttribute("TryToIntegrate"))
                    extA.TryIntegrate = Flag(xEl, "TryToIntegrate");
                if (xEl.HasAttribute("ShowOnToolbar"))
                    extA.ShowOnToolbar = Flag(xEl, "ShowOnToolbar");

                tools.Add(extA);
            }

            return tools;
        }

        private static string Required(XmlElement tool, string name) =>
            tool.HasAttribute(name) ? tool.GetAttribute(name) : throw new InvalidDataException($"A tool has no {name}.");

        private static bool Flag(XmlElement tool, string name) =>
            bool.TryParse(tool.GetAttribute(name), out bool value) ? value : throw new InvalidDataException($"{name} of a tool is neither True nor False.");
    }
}