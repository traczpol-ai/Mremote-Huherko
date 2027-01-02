using System;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Security.MasterPassword.WindowsRuntime;
using HuherkoRemote.UI.Dialogs;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>
    /// The key of this program in Windows Hello. The signature is RSA with PKCS #1 v1.5, which has no random part, so it can serve
    /// as a key.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class WindowsHello : IWindowsHello
    {
        private const string KeyName = "HuherkoRemote.MasterPassword";

        public bool IsAvailable
        {
            get
            {
                // In a remote session, the camera, the reader and the key belong to the other computer.
                if (Runtime.IsPortableEdition || SystemInformation.TerminalServerSession) return false;
                try
                {
                    return Task.Run(KeyCredentials.IsSupportedAsync).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionMessage("Windows Hello is not available", ex, MessageClass.DebugMsg);
                    return false;
                }
            }
        }

        public HelloSignature Sign(byte[] challenge, bool createKey)
        {
            try
            {
                return WindowsHelloForm.Run(cancellation => SignAsync(challenge, createKey, cancellation)) ?? new HelloSignature(HelloStatus.Refused);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Windows Hello failed", ex, MessageClass.WarningMsg);
                return new HelloSignature(HelloStatus.Refused);
            }
        }

        private static async Task<HelloSignature> SignAsync(byte[] challenge, bool createKey, CancellationToken cancellation)
        {
            (KeyCredentialStatus status, KeyCredential key) = await KeyCredentials.OpenAsync(KeyName, cancellation);
            if (status == KeyCredentialStatus.NotFound)
            {
                if (!createKey) return new HelloSignature(HelloStatus.KeyMissing);
                (status, key) = await KeyCredentials.RequestCreateAsync(KeyName, KeyCredentialCreationOption.FailIfExists, cancellation);
            }

            if (status != KeyCredentialStatus.Success) return Refused(status);

            using (key)
            {
                (status, byte[] signature) = await key.RequestSignAsync(challenge, cancellation);
                return status == KeyCredentialStatus.Success ? new HelloSignature(HelloStatus.Signed, signature) : Refused(status);
            }
        }

        private static HelloSignature Refused(KeyCredentialStatus status)
        {
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Windows Hello did not unlock: {status}", true);
            return new HelloSignature(HelloStatus.Refused);
        }
    }
}
