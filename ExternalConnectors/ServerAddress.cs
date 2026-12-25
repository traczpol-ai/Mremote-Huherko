using Microsoft.Win32;

namespace ExternalConnectors;

/// <summary>
/// Decides which address of a password vault the token or API key may be sent to. The application sets the question
/// and the text, because it knows the language of the user.
/// </summary>
public static class ServerAddress
{
    // The server the user has allowed, such as http://vault.example.local:8200. Another one is asked about again.
    private const string AllowedValue = "UnencryptedServer";

    /// <summary>Asks whether secrets may be sent to this server without encryption.</summary>
    public static Func<string, bool> ConfirmUnencrypted { get; set; } = _ => false;

    /// <summary>What to tell the user when the first server redirects to the second one, which gets nothing.</summary>
    public static Func<string, string, string> RedirectRefusedText { get; set; } =
        (from, to) => $"{from} redirects to {to}. Nothing was sent there.";

    /// <summary>
    /// Whether requests may go to the address. Asks once per server for http://, except on this computer. What is not an
    /// address at all is left to the client, which refuses it.
    /// </summary>
    /// <param name="key">The key of the connector, which keeps the answer.</param>
    internal static bool IsAllowed(string url, RegistryKey key)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttp || address.IsLoopback)
            return true;

        string server = address.GetLeftPart(UriPartial.Authority);
        if (string.Equals(key.GetValue(AllowedValue) as string, server, StringComparison.OrdinalIgnoreCase)) return true;
        if (!ConfirmUnencrypted(server)) return false;

        key.SetValue(AllowedValue, server);
        return true;
    }
}
