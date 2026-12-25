using System;
using System.Net;
using System.Net.Sockets;

namespace HuherkoRemote.Connection.Protocol.Http
{
    /// <summary>
    /// Builds the address of a web connection from its host name field, which may also hold a path
    /// (intranet/login), a port or the whole address, and from its port field.
    /// </summary>
    internal static class HttpAddress
    {
        public static string Build(string scheme, string hostname, int port, int defaultPort)
        {
            string prefix = scheme + "://";
            string address = hostname.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? hostname[prefix.Length..] : hostname;

            int pathStart = address.IndexOfAny(['/', '?', '#']);
            string path = pathStart < 0 ? string.Empty : address[pathStart..];
            string server = pathStart < 0 ? address : address[..pathStart];

            int hostStart = server.LastIndexOf('@') + 1;
            string login = server[..hostStart];
            string host = server[hostStart..];
            if (IsIPv6WithoutBrackets(host)) host = $"[{host}]";

            // A port written in the address is the more exact one: the port field always holds some value.
            if (port != defaultPort && !HasPort(host)) host += $":{port}";

            return prefix + login + host + path;
        }

        private static bool HasPort(string host)
        {
            return host.LastIndexOf(':') > host.LastIndexOf(']');
        }

        private static bool IsIPv6WithoutBrackets(string host)
        {
            return host.Contains(':') && !host.Contains('[') &&
                   IPAddress.TryParse(host, out IPAddress address) && address.AddressFamily == AddressFamily.InterNetworkV6;
        }
    }
}
