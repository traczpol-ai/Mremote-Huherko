using System;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.Security;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml
{
    /// <summary>
    /// The connection nodes are written as in 2.9. What format 3.0 changes is how the key is derived:
    /// once for the whole file, from the settings on the root element, so versions that read only up
    /// to 2.9 must not try to open it.
    /// </summary>
    // ReSharper disable once InconsistentNaming
    [SupportedOSPlatform("windows")]
    public class XmlConnectionNodeSerializer30(ICryptographyProvider cryptographyProvider,
                                         SecureString encryptionKey,
                                         SaveFilter saveFilter)
        : XmlConnectionNodeSerializer29(cryptographyProvider, encryptionKey, saveFilter)
    {
        public override Version Version { get; } = new Version(3, 0);
    }
}
