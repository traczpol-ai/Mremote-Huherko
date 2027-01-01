using System;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>The private key to log in with: a file of the user, or the content of one from a password vault.</summary>
internal sealed class LoginKey
{
    private LoginKey(string name, string? path, byte[]? content)
    {
        Name = name;
        Path = path;
        Content = content;
    }

    /// <summary>What the user knows the key by.</summary>
    public string Name { get; }

    public string? Path { get; }

    public byte[]? Content { get; }

    public static LoginKey FromFile(string path) => new(System.IO.Path.GetFileName(path), path, null);

    /// <param name="name">What the user knows the key by.</param>
    /// <param name="content">It is copied, so that the caller can clear it.</param>
    public static LoginKey FromVault(string name, byte[] content) => new(name, null, (byte[])content.Clone());

    /// <summary>A key whose content can be cleared without this one. <see cref="LoginPreparer"/> does that after use.</summary>
    public LoginKey Copy() => Content is null ? this : FromVault(Name, Content);

    public void Clear()
    {
        if (Content is not null)
        {
            Array.Clear(Content);
        }
    }

    public override string ToString() => Name;
}

/// <summary>Who logs in, and with what.</summary>
/// <param name="UseAgent">Whether the keys of an SSH agent may be used.</param>
internal sealed record SshLogin(string User, string Password, LoginKey? Key = null, bool UseAgent = false)
{
    // The text that a record makes of itself would contain the password.
    public override string ToString() => User;
}
