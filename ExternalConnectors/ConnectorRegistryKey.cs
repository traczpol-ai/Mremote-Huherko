using Microsoft.Win32;

namespace ExternalConnectors;

/// <summary>
/// The key of the current user with the last input for a password vault, such as its address. Values that
/// mRemoteNG saved are copied once; its own key is only read.
/// </summary>
internal static class ConnectorRegistryKey
{
    private const string Root = @"SOFTWARE\HuherkoRemote\Connectors\";

    /// <summary>The path below the hive of the current user.</summary>
    internal static string Path(string name) => Root + name;

    /// <param name="name">The name of the connector.</param>
    /// <param name="earlierKey">The key of mRemoteNG for the same connector.</param>
    internal static RegistryKey Open(string name, string earlierKey) => Open(Registry.CurrentUser, Path(name), earlierKey);

    internal static RegistryKey Open(RegistryKey hive, string path, string earlierPath)
    {
        RegistryKey key = hive.CreateSubKey(path);
        using RegistryKey? earlier = hive.OpenSubKey(earlierPath);
        if (earlier == null) return key;

        string[] existing = key.GetValueNames();
        foreach (string value in earlier.GetValueNames().Except(existing, StringComparer.OrdinalIgnoreCase))
        {
            if (earlier.GetValue(value) is { } data) key.SetValue(value, data, earlier.GetValueKind(value));
        }

        return key;
    }
}
