using System;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>Trusted public host keys, one for each host and port.</summary>
internal interface IHostKeyStore
{
    /// <summary>The trusted key of the server, or null if the server is not known.</summary>
    /// <exception cref="HostKeyStoreException">The store cannot be read or is damaged.</exception>
    HostPublicKey? Find(HostEndpoint endpoint);

    /// <summary>Saves the key of a server which has no other trusted key.</summary>
    /// <exception cref="HostKeyStoreException">The key was not saved.</exception>
    void Add(HostEndpoint endpoint, HostPublicKey key);

    /// <summary>Replaces the trusted key, only if it still is <paramref name="expected"/>.</summary>
    /// <exception cref="HostKeyStoreException">The key was not replaced.</exception>
    void Replace(HostEndpoint endpoint, HostPublicKey expected, HostPublicKey replacement);
}

internal enum HostKeyStoreError
{
    Unavailable,
    Corrupted,
    Conflict,
    WriteFailed,
}

internal sealed class HostKeyStoreException : Exception
{
    public HostKeyStoreException(HostKeyStoreError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public HostKeyStoreError Error { get; }
}
