using System;
using System.Linq;
using System.Net;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace HuherkoRemote.Config.Putty
{
    /// <summary>The settings of a saved session of PuTTY that say which private key is used.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed record PuttyKeySettings(string KeyFile, bool UseAgent)
    {
        private const string SessionsKey = @"Software\SimonTatham\PuTTY\Sessions";
        private const string DefaultSession = "Default Settings";

        internal static PuttyKeySettings None { get; } = new("", true);

        /// <param name="sessionName">As a connection names it. Without a name PuTTY uses its default settings.</param>
        internal static PuttyKeySettings Read(string? sessionName) => Read(Registry.CurrentUser, SessionsKey, sessionName);

        internal static PuttyKeySettings Read(RegistryKey root, string sessionsKey, string? sessionName)
        {
            string wanted = string.IsNullOrEmpty(sessionName) ? DefaultSession : sessionName;
            using RegistryKey? sessions = root.OpenSubKey(sessionsKey);
            string? name = sessions?.GetSubKeyNames().FirstOrDefault(key => WebUtility.UrlDecode(key.Replace("+", "%2B")) == wanted);
            using RegistryKey? session = name == null ? null : sessions?.OpenSubKey(name);
            return session == null
                ? None
                : new PuttyKeySettings(session.GetValue("PublicKeyFile") as string ?? "", session.GetValue("TryAgent") is not 0);
        }
    }
}
