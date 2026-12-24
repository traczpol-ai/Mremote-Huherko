using System;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// The host key check of one SSH.NET client. SSH.NET raises the event on its message listener
/// thread during the key exchange, before user authentication. The gate therefore never asks the
/// user: it accepts a trusted key and otherwise records what was presented and refuses it.
/// </summary>
internal sealed class HostKeyGate
{
    private readonly object _sync = new();
    private readonly HostKeyVerifier _verifier;
    private readonly HostPublicKey? _requiredKey;
    private HostPublicKey? _acceptedKey;
    private HostKeyVerification? _rejection;

    public HostKeyGate(HostKeyVerifier verifier, HostEndpoint endpoint, HostPublicKey? requiredKey = null)
    {
        _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));
        Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _requiredKey = requiredKey;
    }

    public HostEndpoint Endpoint { get; }

    public HostPublicKey? AcceptedKey
    {
        get
        {
            lock (_sync)
            {
                return _acceptedKey;
            }
        }
    }

    public HostKeyVerification? Rejection
    {
        get
        {
            lock (_sync)
            {
                return _rejection;
            }
        }
    }

    public void OnHostKeyReceived(object? sender, HostKeyEventArgs e)
    {
        // SSH.NET trusts every key unless a handler says otherwise.
        e.CanTrust = false;

        lock (_sync)
        {
            HostKeyVerification result = Evaluate(e.HostKeyName, e.HostKey);
            if (result.Status == HostKeyStatus.Match)
            {
                _acceptedKey = result.PresentedKey;
                e.CanTrust = true;
            }
            else
            {
                _rejection = result;
            }
        }
    }

    private HostKeyVerification Evaluate(string algorithm, byte[] hostKey)
    {
        // A repeated key exchange must present the key which was accepted at the start of the session.
        if (_acceptedKey is not null)
        {
            return HostKeyVerifier.Compare(Endpoint, algorithm, hostKey, _acceptedKey);
        }

        HostKeyVerification stored = _verifier.Verify(Endpoint, algorithm, hostKey);
        if (stored.Status == HostKeyStatus.Match && _requiredKey is not null && !_requiredKey.Equals(stored.PresentedKey))
        {
            return stored with { Status = HostKeyStatus.Changed, KnownKey = _requiredKey };
        }

        return stored;
    }
}
