using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Window;
using System;
using System.IO;
using HuherkoRemote.Messages;
using WeifenLuo.WinFormsUI.Docking;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Settings
{
    [SupportedOSPlatform("windows")]
    public class DockPanelLayoutLoader
    {
        private readonly FrmMain _mainForm;
        private readonly MessageCollector _messageCollector;

        public DockPanelLayoutLoader(FrmMain mainForm, MessageCollector messageCollector)
        {
            if (mainForm == null)
                throw new ArgumentNullException(nameof(mainForm));
            if (messageCollector == null)
                throw new ArgumentNullException(nameof(messageCollector));

            _mainForm = mainForm;
            _messageCollector = messageCollector;
        }

        public void LoadPanelsFromXml()
        {
            try
            {
                while (_mainForm.pnlDock.Contents.Count > 0)
                {
                    DockContent dc = (DockContent)_mainForm.pnlDock.Contents[0];
                    dc.Close();
                }

#if !PORTABLE
                string oldPath =
 Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "\\" + SettingsFileInfo.DataFolderName + "\\" + SettingsFileInfo.LayoutFileName;
#endif
                string newPath = SettingsFileInfo.SettingsPath + "\\" + SettingsFileInfo.LayoutFileName;
                if (File.Exists(newPath))
                {
                    _mainForm.pnlDock.LoadFromXml(newPath, GetContentFromPersistString);
#if !PORTABLE
				}
				else if (File.Exists(oldPath))
				{
					_mainForm.pnlDock.LoadFromXml(oldPath, GetContentFromPersistString);
#endif
                }
                else
                {
                    _mainForm.SetDefaultLayout();
                }
            }
            catch (Exception ex)
            {
                _messageCollector.AddExceptionMessage("LoadPanelsFromXML failed", ex);
            }
        }

        /// <summary>pnlLayout.xml has the full class name of each window. Files of mRemote and mRemoteNG have the names of their time.</summary>
        internal static string ToCurrentTypeName(string persistString)
        {
            foreach (string earlier in new[] { "mRemote.", "mRemoteNG." })
            {
                if (persistString.StartsWith(earlier, StringComparison.Ordinal))
                    return "HuherkoRemote." + persistString[earlier.Length..];
            }

            return persistString;
        }

        private IDockContent? GetContentFromPersistString(string persistString)
        {
            persistString = ToCurrentTypeName(persistString);

            try
            {
                if (persistString == typeof(ConfigWindow).ToString())
                    return AppWindows.ConfigForm;

                if (persistString == typeof(ConnectionTreeWindow).ToString())
                    return AppWindows.TreeForm;

                if (persistString == typeof(ErrorAndInfoWindow).ToString())
                    return AppWindows.ErrorsForm;

                if (persistString == typeof(ConnectionSearchWindow).ToString())
                    return AppWindows.SearchForm;
            }
            catch (Exception ex)
            {
                _messageCollector.AddExceptionMessage("GetContentFromPersistString failed", ex);
            }

            return null;
        }
    }
}