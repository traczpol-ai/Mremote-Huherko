namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>
    /// A private key of the user on this computer that Windows only uses after a face, a fingerprint or the PIN was checked.
    /// Replaced by tests: a build machine has no Windows Hello.
    /// </summary>
    internal interface IWindowsHello
    {
        /// <summary>False without the hardware or a PIN, if an administrator forbids it, in a remote desktop session and in the portable edition.</summary>
        bool IsAvailable { get; }

        /// <summary>Signs the challenge after the user has been checked. The same challenge always gives the same signature.</summary>
        /// <param name="createKey">Makes the key if there is none.</param>
        HelloSignature Sign(byte[] challenge, bool createKey);
    }

    internal enum HelloStatus
    {
        Signed,

        /// <summary>The user cancelled it or was not recognized.</summary>
        Refused,

        /// <summary>There is no key any more, for example because the PIN was reset.</summary>
        KeyMissing
    }

    internal sealed record HelloSignature(HelloStatus Status, byte[] Value = null);
}
