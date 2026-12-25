using Microsoft.Win32;
using System.Runtime.Versioning;
using HuherkoRemote.App.Info;
using HuherkoRemote.Tools.WindowsRegistry;

namespace HuherkoRemote.Config.Settings.Registry
{
    [SupportedOSPlatform("windows")]
    public static class CommonRegistrySettings
    {
        #region general update registry settings

        /// <summary>
        /// Indicates whether searching for updates is allowed. If false, there is no way to update directly from Huherko Remote.
        /// </summary>
        /// <remarks>
        /// Default value is true, which allows check for updates.
        /// </remarks>
        public static bool AllowCheckForUpdates { get; private set; }

        /// <summary>
        /// Indicates whether automatic search for updates is allowed.
        /// </summary>
        /// <remarks>
        /// Default value is true, which allows check for updates automatically.
        /// </remarks>
        public static bool AllowCheckForUpdatesAutomatical { get; private set; }

        /// <summary>
        /// Indicates whether a manual search for updates is allowed.
        /// </summary>
        /// <remarks>
        /// The default value is true, enabling the manual check for updates.
        /// </remarks>
        public static bool AllowCheckForUpdatesManual { get; private set; }


        #endregion

        #region general credential registry settings

        /// <summary>
        /// Specifies whether the export of passwords for saved connections is allowed.
        /// </summary>
        public static bool AllowExportPasswords { get; private set; }

        /// <summary>
        /// Specifies whether the export of usernames for saved connections is allowed.
        /// </summary>
        public static bool AllowExportUsernames { get; private set; }

        /// <summary>
        /// Specifies whether the saving of usernames for saved connections is allowed.
        /// </summary>
        public static bool AllowSavePasswords { get; private set; }

        /// <summary>
        /// Specifies whether the saving of passwords for saved connections is allowed.
        /// </summary>
        public static bool AllowSaveUsernames { get; private set; }

        #endregion

        #region general notification registry settings

        /// <summary>
        /// Specifies whether logging to a file is allowed or not.
        /// </summary>
        public static bool AllowLogging { get; private set; }

        /// <summary>
        /// Specifies whether notifications are allowed or not.
        /// </summary>
        public static bool AllowNotifications { get; private set; }

        /// <summary>
        /// Specifies whether pop-up notifications are allowed or not.
        /// </summary>
        public static bool AllowPopups { get; private set; }

        #endregion

        static CommonRegistrySettings() => Load();

        /// <summary>Reads the policies. Once at the start; internal so that tests can read their own.</summary>
        internal static void Load()
        {
            IRegistryRead regValueUtility = new WinRegistry();
            RegistryHive hive = WindowsRegistryInfo.Hive;

            #region update registry settings

            string updateSubkey = WindowsRegistryInfo.Update;

            AllowCheckForUpdates = regValueUtility.GetBoolValue(hive, updateSubkey, nameof(AllowCheckForUpdates), true);
            AllowCheckForUpdatesAutomatical = regValueUtility.GetBoolValue(hive, updateSubkey, nameof(AllowCheckForUpdatesAutomatical), AllowCheckForUpdates);
            AllowCheckForUpdatesManual = regValueUtility.GetBoolValue(hive, updateSubkey, nameof(AllowCheckForUpdatesManual), AllowCheckForUpdates);
            

            #endregion

            #region credential registry settings

            string credentialSubkey = WindowsRegistryInfo.Credential;

            AllowExportPasswords = regValueUtility.GetBoolValue(hive, credentialSubkey, nameof(AllowExportPasswords), true);
            AllowExportUsernames = regValueUtility.GetBoolValue(hive, credentialSubkey, nameof(AllowExportUsernames), true);
            AllowSavePasswords = regValueUtility.GetBoolValue(hive, credentialSubkey, nameof(AllowSavePasswords), true);
            AllowSaveUsernames = regValueUtility.GetBoolValue(hive, credentialSubkey, nameof(AllowSaveUsernames), true);

            #endregion

            #region notification registry settings

            string notificationSubkey = WindowsRegistryInfo.Notification;

            AllowLogging = regValueUtility.GetBoolValue(hive, notificationSubkey, nameof(AllowLogging), true);
            AllowNotifications = regValueUtility.GetBoolValue(hive, notificationSubkey, nameof(AllowNotifications), true);
            AllowPopups = regValueUtility.GetBoolValue(hive, notificationSubkey, nameof(AllowPopups), true);

            #endregion

        }
    }
}