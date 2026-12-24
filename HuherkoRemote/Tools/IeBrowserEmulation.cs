// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;
using HuherkoRemote.App;

namespace HuherkoRemote.Tools
{
    /// <summary>
    /// Sets how the Internet Explorer control behaves inside this program. Without these registry values it acts like
    /// Internet Explorer 7. Microsoft describes them as "Internet Feature Controls".
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class IeBrowserEmulation
    {
        private const string BrowserEmulation = "FEATURE_BROWSER_EMULATION";

        // 32-bit and 64-bit programs read different keys.
        private static readonly string[] FeatureControlKeys =
        [
            @"Software\Microsoft\Internet Explorer\Main\FeatureControl",
            @"Software\Wow6432Node\Microsoft\Internet Explorer\Main\FeatureControl"
        ];

        private static readonly string[] EnabledFeatures =
        [
            "FEATURE_AJAX_CONNECTIONEVENTS", "FEATURE_DISABLE_LEGACY_COMPRESSION", "FEATURE_DISABLE_NAVIGATION_SOUNDS",
            "FEATURE_DOMSTORAGE", "FEATURE_ENABLE_CLIPCHILDREN_OPTIMIZATION", "FEATURE_GPU_RENDERING",
            "FEATURE_MANAGE_SCRIPT_CIRCULAR_REFS", "FEATURE_SCRIPTURL_MITIGATION", "FEATURE_STATUS_BAR_THROTTLING",
            "FEATURE_TABBED_BROWSING", "FEATURE_VALIDATE_NAVIGATE_URL", "FEATURE_WEBOC_DOCUMENT_ZOOM",
            "FEATURE_WEBOC_MOVESIZECHILD", "FEATURE_WEBSOCKET", "FEATURE_XMLHTTP"
        ];

        private static readonly string[] DisabledFeatures =
        [
            "FEATURE_ADDON_MANAGEMENT", "FEATURE_BLOCK_LMZ_OBJECT", "FEATURE_BLOCK_LMZ_SCRIPT",
            "FEATURE_IVIEWOBJECTDRAW_DMLT9_WITH_GDI", "FEATURE_LOCALMACHINE_LOCKDOWN", "FEATURE_SPELLCHECKING",
            "FEATURE_WEBOC_POPUPMANAGEMENT", "FEATURE_WINDOW_RESTRICTIONS"
        ];

        public static void Register()
        {
            try
            {
                Write(BrowserEmulation, DocumentMode());
                foreach (string feature in EnabledFeatures) Write(feature, 1);
                foreach (string feature in DisabledFeatures) Write(feature, 0);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage("IeBrowserEmulation.Register() failed.", ex);
            }
        }

        /// <summary>The portable version leaves nothing behind in the registry.</summary>
        public static void Unregister()
        {
#if PORTABLE
            try
            {
                foreach (string feature in (string[])[BrowserEmulation, .. EnabledFeatures, .. DisabledFeatures])
                foreach (string root in FeatureControlKeys)
                {
                    using RegistryKey key = Registry.CurrentUser.OpenSubKey($@"{root}\{feature}", true);
                    key?.DeleteValue(ProgramName, false);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage("IeBrowserEmulation.Unregister() failed.", ex);
            }
#endif
        }

        private static string ProgramName => Path.GetFileName(Environment.ProcessPath);

        private static void Write(string feature, int value)
        {
            foreach (string root in FeatureControlKeys)
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey($@"{root}\{feature}");
                key.SetValue(ProgramName, value, RegistryValueKind.DWord);
            }
        }

        /// <summary>
        /// The mode of the installed Internet Explorer for pages with a DOCTYPE: its major version times 1000. Versions
        /// before 10 wrote theirs to "Version" only.
        /// </summary>
        private static int DocumentMode()
        {
            using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Internet Explorer");
            string installed = (key?.GetValue("svcVersion") ?? key?.GetValue("Version"))?.ToString() ?? "";
            return Version.TryParse(installed, out Version version) ? Math.Clamp(version.Major, 9, 11) * 1000 : 9000;
        }
    }
}
