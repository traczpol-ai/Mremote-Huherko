using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace ExternalConnectors;

/// <summary>
/// A secret in the registry key of a connector, encrypted by Windows (DPAPI) for the current user. Values that earlier
/// versions stored as plain text are read and replaced. They keep their name, because <see cref="ConnectorRegistryKey"/>
/// would copy a missing value again.
/// </summary>
internal static class ProtectedRegistryValue
{
    private const string Prefix = "dpapi:";

    /// <summary>Ties a value to this use, so that DPAPI data made for anything else does not open here.</summary>
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Huherko Remote connector secret");

    /// <returns>Empty if there is no value, or if it was protected for another user or computer.</returns>
    internal static string Read(RegistryKey key, string name)
    {
        string stored = key.GetValue(name) as string ?? "";
        if (stored.StartsWith(Prefix, StringComparison.Ordinal)) return Unprotect(stored[Prefix.Length..]);

        ProtectPlainText(key, name);
        return stored;
    }

    internal static void Write(RegistryKey key, string name, string secret)
    {
        string stored;
        try
        {
            stored = Protect(secret);
        }
        catch (CryptographicException)
        {
            // DPAPI is not available in every logon session. The user has to type the secret again then.
            stored = "";
        }

        key.SetValue(name, stored);
    }

    /// <summary>Replaces a value that is stored as plain text.</summary>
    internal static void ProtectPlainText(RegistryKey key, string name)
    {
        if (key.GetValue(name) is not string { Length: > 0 } stored || stored.StartsWith(Prefix, StringComparison.Ordinal)) return;

        try
        {
            key.SetValue(name, Protect(stored));
        }
        catch (CryptographicException)
        {
            // Without DPAPI the value stays, because it may be the only copy. The next start tries again.
        }
    }

    private static string Protect(string secret) =>
        secret.Length == 0 ? "" : Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser));

    private static string Unprotect(string base64)
    {
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(base64), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return "";
        }
    }
}
