using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace HuherkoRemote.Connection
{
    /// <summary>
    /// The address typed in the quick connect box: [user@]host[:port]. The user name may hold an '@' itself
    /// (user@domain), and an IPv6 address with a port is written in brackets: [2001:db8::1]:22.
    /// </summary>
    internal sealed record QuickConnectAddress(string Username, string Host, int? Port)
    {
        /// <exception cref="FormatException">The text after the host name is not a port number.</exception>
        public static QuickConnectAddress Parse(string text)
        {
            // A host name cannot hold an '@', so everything before the last one belongs to the user name.
            int at = text.LastIndexOf('@');
            string username = at < 0 ? string.Empty : text[..at];
            string address = text[(at + 1)..];

            if (address.StartsWith('['))
            {
                int end = address.IndexOf(']');
                string host = end < 0 ? string.Empty : address[1..end];
                if (!IsIPv6(host)) throw InvalidAddress(address);

                string rest = address[(end + 1)..];
                if (rest.Length == 0) return new QuickConnectAddress(username, host, null);
                if (rest[0] != ':') throw InvalidAddress(address);
                return new QuickConnectAddress(username, host, ParsePort(rest[1..], address));
            }

            int colon = address.IndexOf(':');
            if (colon < 0 || IsIPv6(address)) return new QuickConnectAddress(username, address, null);

            return new QuickConnectAddress(username, address[..colon], ParsePort(address[(colon + 1)..], address));
        }

        /// <summary>Writes the host and port so that <see cref="Parse"/> reads the same ones back.</summary>
        public static string Format(string host, int? port)
        {
            if (port == null) return host;
            return IsIPv6(host) ? $"[{host}]:{port}" : $"{host}:{port}";
        }

        private static bool IsIPv6(string host)
        {
            // TryParse also takes an address in brackets, and then ignores a port that follows it.
            return host.Contains(':') && !host.Contains('[') &&
                   IPAddress.TryParse(host, out IPAddress address) && address.AddressFamily == AddressFamily.InterNetworkV6;
        }

        private static int ParsePort(string text, string address)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) &&
                   port is > 0 and <= IPEndPoint.MaxPort
                ? port
                : throw InvalidAddress(address);
        }

        private static FormatException InvalidAddress(string address) => new($"\"{address}\"");
    }
}
