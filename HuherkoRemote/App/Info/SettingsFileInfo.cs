using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Connection;

namespace HuherkoRemote.App.Info
{
    [SupportedOSPlatform("windows")]
    public static class SettingsFileInfo
    {
        private static readonly string? ExePath = Path.GetDirectoryName(Assembly.GetAssembly(typeof(ConnectionInfo))?.Location);

        private const string InstalledDataFolderName = "mRemoteNG Connection Manager";

        /// <summary>
        /// The folder in %APPDATA% and %LOCALAPPDATA% with the connections, the options kept in files and
        /// the log. It still has the product name of mRemoteNG 1.77 and later, so that an upgrade finds
        /// the data where it is and going back to mRemoteNG finds it too. Do not rename it.
        /// </summary>
        public static string DataFolderName { get; } = GetDataFolderName(Application.ProductName);

        /// <summary>Another program that loads this assembly, such as a test host, gets a folder of its own.</summary>
        internal static string GetDataFolderName(string? productName) =>
            string.IsNullOrEmpty(productName) || productName == GeneralAppInfo.DisplayName
                ? InstalledDataFolderName
                : productName;

        // ExePath resolves the running assembly's own directory and is always available at runtime.
        public static string SettingsPath => Runtime.IsPortableEdition ? ExePath! : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\" + DataFolderName;

        public static string LayoutFileName { get; } = "pnlLayout.xml";
        public static string ExtAppsFilesName { get; } = "extApps.xml";
        public static string ThemesFileName { get; } = "Themes.xml";
        public static string LocalConnectionProperties { get; } = "LocalConnectionProperties.xml";

        public static string ThemeFolder { get; } =
            SettingsPath != null ? Path.Combine(SettingsPath, "Themes") : String.Empty;

        public static string InstalledThemeFolder { get; } =
            ExePath != null ? Path.Combine(ExePath, "Themes") : String.Empty;
    }
}