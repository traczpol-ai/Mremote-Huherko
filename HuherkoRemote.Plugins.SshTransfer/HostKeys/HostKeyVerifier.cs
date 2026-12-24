using System;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

internal enum HostKeyStatus
{
    New,
    Match,
    Changed,
    UnsupportedAlgorithm,
    StoreError,
}

/// <summary>The result of checking the key which a server presented.</summary>
internal sealed record HostKeyVerification(
    HostEndpoint Endpoint,
    HostKeyStatus Status,
    string Algorithm,
    string Fingerprint,
    HostPublicKey? PresentedKey,
    HostPublicKey? KnownKey,
    string? ErrorDetail = null);

/// <summary>Compares presented host keys with trusted ones. It never changes the store.</summary>
internal sealed class HostKeyVerifier
{
    private readonly IHostKeyStore _store;

    public HostKeyVerifier(IHostKeyStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public HostKeyVerification Verify(HostEndpoint endpoint, string algorithm, byte[] hostKey)
    {
        return TryRead(algorithm, hostKey, out HostPublicKey? presented)
            ? Verify(endpoint, presented!)
            : Unsupported(endpoint, algorithm, hostKey);
    }

    public HostKeyVerification Verify(HostEndpoint endpoint, HostPublicKey presented)
    {
        HostPublicKey? known;
        try
        {
            known = _store.Find(endpoint);
        }
        catch (HostKeyStoreException ex)
        {
            return new HostKeyVerification(endpoint, HostKeyStatus.StoreError, presented.KeyType, presented.Fingerprint, presented, null, ex.Message);
        }

        HostKeyStatus status = known is null ? HostKeyStatus.New
            : known.Equals(presented) ? HostKeyStatus.Match
            : HostKeyStatus.Changed;

        return new HostKeyVerification(endpoint, status, presented.KeyType, presented.Fingerprint, presented, known);
    }

    /// <summary>Compares a presented key with one particular key, without reading the store.</summary>
    public static HostKeyVerification Compare(HostEndpoint endpoint, string algorithm, byte[] hostKey, HostPublicKey expected)
    {
        if (!TryRead(algorithm, hostKey, out HostPublicKey? presented))
        {
            return Unsupported(endpoint, algorithm, hostKey);
        }

        HostKeyStatus status = expected.Equals(presented) ? HostKeyStatus.Match : HostKeyStatus.Changed;
        return new HostKeyVerification(endpoint, status, presented!.KeyType, presented.Fingerprint, presented, expected);
    }

    private static bool TryRead(string algorithm, byte[] hostKey, out HostPublicKey? key)
    {
        if (HostPublicKey.TryParse(hostKey, out HostPublicKey? parsed) && HostPublicKey.IsAlgorithmForKeyType(algorithm, parsed.KeyType))
        {
            key = parsed;
            return true;
        }

        key = null;
        return false;
    }

    private static HostKeyVerification Unsupported(HostEndpoint endpoint, string algorithm, byte[] hostKey) =>
        new(endpoint, HostKeyStatus.UnsupportedAlgorithm, algorithm, HostPublicKey.ComputeFingerprint(hostKey), null, null);
}
