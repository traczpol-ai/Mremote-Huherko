using System;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml
{
    /// <summary>
    /// A connections file whose structure or encryption settings are not valid. It is deliberately
    /// not a decryption failure: another password cannot help, so none is asked for.
    /// </summary>
    public class ConnectionFileFormatException(string message) : Exception(message);
}
