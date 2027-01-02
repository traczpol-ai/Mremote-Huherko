namespace HuherkoRemote.PluginContracts;

/// <summary>What an SSH session logs in with. It has no text of its own, so that no secret gets into a log by mistake.</summary>
public sealed class PluginSshLogin
{
    /// <summary>Whether the login comes from a password vault. It then is only for the server of the connection.</summary>
    public bool IsFromVault { get; init; }

    public string Username { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    /// <summary>A private key from the vault as the content of a PuTTY key file, or null. The receiver clears it after use.</summary>
    public byte[]? PrivateKey { get; init; }

    /// <summary>The path of the private key that the settings of PuTTY name, or an empty text.</summary>
    public string KeyFile { get; init; } = string.Empty;

    /// <summary>Whether the keys of an SSH agent may be used.</summary>
    public bool UseAgent { get; init; } = true;
}
