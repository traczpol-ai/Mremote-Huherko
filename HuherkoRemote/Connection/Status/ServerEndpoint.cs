using System;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Container;

namespace HuherkoRemote.Connection.Status
{
    public enum ServerStatus
    {
        /// <summary>Not checked, or this computer could not find out, for example without a network.</summary>
        Unknown,

        /// <summary>The port of the connection accepted a TCP connection.</summary>
        Available,

        /// <summary>The server refused it or did not answer.</summary>
        Unavailable
    }

    /// <summary>A port that this computer connects to directly.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed record ServerEndpoint(string Host, int Port)
    {
        /// <returns>Null if a check would not say whether the connection works, so that its status stays unknown.</returns>
        public static ServerEndpoint Of(ConnectionInfo info)
        {
            if (info is null or ContainerInfo) return null;

            bool isDirect = info.Protocol switch
            {
                ProtocolType.RDP => info.RDGatewayUsageMethod == RDGatewayUsageMethod.Never,
                ProtocolType.VNC or ProtocolType.ARD => info.VNCProxyType == ProtocolVNC.ProxyType.ProxyNone,
                ProtocolType.SSH1 or ProtocolType.SSH2 or ProtocolType.Telnet or ProtocolType.Rlogin or ProtocolType.RAW
                    or ProtocolType.HTTP or ProtocolType.HTTPS or ProtocolType.WinBox => true,
                _ => false
            };
            if (!isDirect || !string.IsNullOrEmpty(info.SSHTunnelConnectionName)) return null;

            string host = (info.Hostname ?? "").Trim().ToLowerInvariant();
            // A web address can have a path or a port of its own in this field.
            if (info.Port is < 1 or > 65535 || Uri.CheckHostName(host) == UriHostNameType.Unknown) return null;

            // A plugin finds the address of these, and may ask a cloud service for it.
            return Runtime.PluginService.AddressResolversOf(info).Count > 0 ? null : new ServerEndpoint(host, info.Port);
        }
    }
}
