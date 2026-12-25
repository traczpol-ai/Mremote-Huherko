using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools.WindowsRegistry;

namespace HuherkoRemote.Config.Settings.Registry
{
    [SupportedOSPlatform("windows")]
    internal static class PolicyReader
    {
        /// <summary>The values already reported in this session: the pages of the options read them again.</summary>
        private static readonly HashSet<string> Reported = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Reads one policy. A value that cannot be used is reported and left out on its own: one
        /// typing mistake must not switch off the other policies of the page.
        /// </summary>
        public static WinRegistryEntry<T> ReadPolicy<T>(this WinRegistryEntry<T> entry, MessageCollector messageCollector = null)
        {
            string reason = "";
            try
            {
                entry.Read();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                reason = ex.Message;
            }

            if (reason == "" && !entry.IsUnusable) return entry;

            string value = $@"{entry.Path}\{entry.Name}";
            lock (Reported)
            {
                if (!Reported.Add(value)) return entry;
            }

            (messageCollector ?? Runtime.MessageCollector).AddMessage(MessageClass.WarningMsg,
                string.Format(Language.RegistryPolicyUnusable, value, reason).TrimEnd());
            return entry;
        }
    }
}
