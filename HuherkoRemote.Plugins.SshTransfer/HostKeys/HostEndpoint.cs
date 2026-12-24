using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// The identity of an SSH server: canonical host and port. A trusted host key is bound to both.
/// </summary>
internal sealed class HostEndpoint : IEquatable<HostEndpoint>
{
    public const int DefaultPort = 22;

    private const int MaxNameLength = 253;
    private const int MaxLabelLength = 63;

    private HostEndpoint(string host, string connectHost, int port)
    {
        Host = host;
        ConnectHost = connectHost;
        Port = port;
    }

    /// <summary>Canonical host which identifies the server in the known-hosts file.</summary>
    public string Host { get; }

    /// <summary>
    /// Host given to the SSH client: as entered, without brackets, internationalized names in ASCII form.
    /// </summary>
    public string ConnectHost { get; }

    public int Port { get; }

    /// <summary>The host field of a known-hosts line: "host" for port 22, otherwise "[host]:port".</summary>
    public string StoreToken => Port == DefaultPort ? Host : string.Create(CultureInfo.InvariantCulture, $"[{Host}]:{Port}");

    public static bool TryCreate(string? host, int port, [NotNullWhen(true)] out HostEndpoint? endpoint, out string error)
    {
        endpoint = null;
        error = string.Empty;

        if (port is < 1 or > 65535)
        {
            error = "The port must be between 1 and 65535.";
            return false;
        }

        string text = host?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            error = "The host name is empty.";
            return false;
        }

        if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            error = "The host name contains whitespace or control characters.";
            return false;
        }

        if (text[0] == '[' || text[^1] == ']')
        {
            if (text.Length < 3 || text[0] != '[' || text[^1] != ']' || !text.Contains(':'))
            {
                error = "Only an IPv6 address can be written in brackets. Enter the port in the port field.";
                return false;
            }

            text = text[1..^1];
        }

        string canonical;
        string connectHost;
        bool valid = text.Contains(':')
            ? TryCanonicalizeIPv6(text, out canonical, out connectHost)
            : TryCanonicalizeName(text, out canonical, out connectHost);

        if (!valid)
        {
            error = "The host name or address is not valid. Enter the port in the port field.";
            return false;
        }

        endpoint = new HostEndpoint(canonical, connectHost, port);
        return true;
    }

    /// <summary>Reads the host field of a known-hosts line.</summary>
    public static bool TryParseStoreToken(string token, [NotNullWhen(true)] out HostEndpoint? endpoint)
    {
        endpoint = null;
        if (!token.StartsWith('['))
        {
            return TryCreate(token, DefaultPort, out endpoint, out _);
        }

        int separator = token.LastIndexOf("]:", StringComparison.Ordinal);
        if (separator < 2 || !int.TryParse(token.AsSpan(separator + 2), NumberStyles.None, CultureInfo.InvariantCulture, out int port))
        {
            return false;
        }

        string host = token[1..separator];
        return !host.StartsWith('[') && TryCreate(host, port, out endpoint, out _);
    }

    public bool Equals(HostEndpoint? other) =>
        other is not null && Port == other.Port && string.Equals(Host, other.Host, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as HostEndpoint);

    public override int GetHashCode() => HashCode.Combine(StringComparer.Ordinal.GetHashCode(Host), Port);

    public override string ToString() => Host.Contains(':')
        ? string.Create(CultureInfo.InvariantCulture, $"[{Host}]:{Port}")
        : string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port}");

    private static bool TryCanonicalizeIPv6(string text, out string canonical, out string connectHost)
    {
        canonical = string.Empty;
        connectHost = string.Empty;

        int zoneStart = text.IndexOf('%');
        string address = zoneStart < 0 ? text : text[..zoneStart];
        string zone = zoneStart < 0 ? string.Empty : text[(zoneStart + 1)..];

        if (zoneStart >= 0 && (zone.Length == 0 || !zone.All(IsZoneCharacter)))
        {
            return false;
        }

        if (!address.All(c => char.IsAsciiHexDigit(c) || c is ':' or '.'))
        {
            return false;
        }

        if (!IPAddress.TryParse(address, out IPAddress? ip) || ip.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        canonical = ip.ToString();
        if (zone.Length > 0)
        {
            if (uint.TryParse(zone, NumberStyles.None, CultureInfo.InvariantCulture, out uint index))
            {
                zone = index.ToString(CultureInfo.InvariantCulture);
            }

            canonical += "%" + zone;
        }

        connectHost = canonical;
        return true;
    }

    private static bool TryCanonicalizeName(string text, out string canonical, out string connectHost)
    {
        canonical = string.Empty;
        connectHost = string.Empty;

        string ascii = text;
        if (!text.All(char.IsAscii))
        {
            try
            {
                ascii = new IdnMapping().GetAscii(text);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        // "host." and "host" name the same server.
        string name = ascii.EndsWith('.') ? ascii[..^1] : ascii;
        if (name.Length is 0 or > MaxNameLength)
        {
            return false;
        }

        string[] labels = name.Split('.');
        if (!labels.All(IsValidLabel))
        {
            return false;
        }

        // A name which ends in a number can only be an IPv4 address. Short, octal and
        // hexadecimal forms are ambiguous and therefore rejected.
        if (IsNumericLabel(labels[^1]) && (ascii.Length != name.Length || labels.Length != 4 || !labels.All(IsDecimalOctet)))
        {
            return false;
        }

        canonical = name.ToLowerInvariant();
        connectHost = ascii;
        return true;
    }

    private static bool IsZoneCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '~';

    private static bool IsValidLabel(string label) =>
        label.Length is >= 1 and <= MaxLabelLength &&
        label[0] != '-' &&
        label[^1] != '-' &&
        label.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool IsNumericLabel(string label) =>
        label.All(char.IsAsciiDigit) ||
        (label.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && label.Skip(2).All(char.IsAsciiHexDigit));

    private static bool IsDecimalOctet(string label) =>
        label.Length is >= 1 and <= 3 &&
        label.All(char.IsAsciiDigit) &&
        (label.Length == 1 || label[0] != '0') &&
        int.Parse(label, CultureInfo.InvariantCulture) <= 255;
}
