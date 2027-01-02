using System;
using System.Runtime.Versioning;
using ExternalConnectors;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Connection
{
    /// <summary>Makes a private key from a password vault ready for use, and tells the user if that is not possible.</summary>
    [SupportedOSPlatform("windows")]
    internal static class VaultKeyFile
    {
        /// <summary>The content of a PuTTY key file. Null if there is no key or it cannot be used, which is reported.</summary>
        internal static byte[]? ToPuttyFile(VaultPrivateKey? key)
        {
            try
            {
                return key?.ToPuttyFile();
            }
            catch (VaultPrivateKeyException ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.VaultKeyUnusable + Environment.NewLine + Describe(ex.Problem));
                return null;
            }
        }

        private static string Describe(PrivateKeyProblem problem) => problem switch
        {
            PrivateKeyProblem.Passphrase => Language.VaultKeyPassphrase,
            PrivateKeyProblem.Unsupported => Language.VaultKeyUnsupported,
            PrivateKeyProblem.TooShort => Language.VaultKeyTooShort,
            _ => Language.VaultKeyUnreadable
        };
    }
}
