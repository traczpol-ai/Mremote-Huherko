using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security;
using ExternalConnectors.AWS;
using HuherkoRemote.Messages;

namespace HuherkoRemote.App
{
    /// <summary>
    /// Encrypts the secrets that earlier versions of the connectors stored as plain text. The program does it and not
    /// the plugin that uses them, because a disabled plugin is not loaded and its secret would stay readable.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectorSecrets
    {
        internal static void ProtectStored(MessageCollector messageCollector)
        {
            try
            {
                EC2FetchDataService.ProtectStoredKey();
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
            {
                // The next start tries again.
                messageCollector.AddExceptionMessage("Encrypting the stored key of AWS failed", ex, MessageClass.WarningMsg);
            }
        }
    }
}
