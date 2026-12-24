using System;
using System.Threading;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// Connects SSH.NET clients with host key verification.
/// <para>
/// A first attempt accepts only the saved key. A new or changed key ends that attempt before user
/// authentication. The user is then asked while no connection is open, the confirmed key is saved,
/// and a second attempt accepts that key and no other.
/// </para>
/// </summary>
internal sealed class HostKeyConnector
{
    // One question at a time, so that a later attempt sees the answer given to an earlier one.
    // Only worker threads wait here; the UI thread never does.
    private static readonly SemaphoreSlim PromptLock = new(1, 1);

    private readonly IHostKeyStore _store;
    private readonly IHostKeyPrompt _prompt;
    private readonly Action<string>? _log;
    private readonly HostKeyVerifier _verifier;

    public HostKeyConnector(IHostKeyStore store, IHostKeyPrompt prompt, Action<string>? log = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        _log = log;
        _verifier = new HostKeyVerifier(store);
    }

    /// <summary>Returns a connected client whose host key is trusted.</summary>
    /// <param name="endpoint">The server to which the clients of <paramref name="createClient"/> connect.</param>
    /// <param name="createClient">Creates a new, not yet connected client.</param>
    /// <param name="cancellationToken">Cancels between the steps of the connection.</param>
    /// <exception cref="HostKeyVerificationException">The host key is not trusted.</exception>
    public TClient Connect<TClient>(HostEndpoint endpoint, Func<TClient> createClient, CancellationToken cancellationToken = default)
        where TClient : BaseClient
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(createClient);
        cancellationToken.ThrowIfCancellationRequested();

        // The store is read before any network traffic: without it no key can be checked.
        HostPublicKey? knownKey = ReadKnownKey(endpoint);

        HostKeyGate first = new(_verifier, endpoint);
        TClient? client = TryConnect(createClient, knownKey, first);
        if (client is not null)
        {
            return Deliver(client, cancellationToken);
        }

        HostKeyVerification rejection = first.Rejection!;
        if (rejection.Status is not (HostKeyStatus.New or HostKeyStatus.Changed))
        {
            throw Failure(rejection);
        }

        HostPublicKey confirmedKey = Confirm(rejection, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        HostKeyGate second = new(_verifier, endpoint, confirmedKey);
        client = TryConnect(createClient, confirmedKey, second);
        if (client is not null)
        {
            return Deliver(client, cancellationToken);
        }

        HostKeyVerification again = second.Rejection!;
        throw again.Status is HostKeyStatus.New or HostKeyStatus.Changed
            ? new HostKeyVerificationException(HostKeyFailure.KeyDiffersAfterConfirmation, endpoint, again)
            : Failure(again);
    }

    // Returns null if the gate refused the host key.
    private static TClient? TryConnect<TClient>(Func<TClient> createClient, HostPublicKey? preferredKey, HostKeyGate gate)
        where TClient : BaseClient
    {
        TClient client = createClient();
        bool connected = false;
        try
        {
            HostKeyAlgorithmPolicy.Apply(client.ConnectionInfo, preferredKey);
            client.HostKeyReceived += gate.OnHostKeyReceived;
            client.Connect();

            // Never hand out a session whose host key was not checked.
            if (gate.AcceptedKey is null || gate.Rejection is not null)
            {
                throw new HostKeyVerificationException(HostKeyFailure.NotVerified, gate.Endpoint, gate.Rejection);
            }

            connected = true;
            return client;
        }
        catch (Exception) when (gate.Rejection is not null)
        {
            return null;
        }
        finally
        {
            if (!connected)
            {
                client.Dispose();
            }
        }
    }

    private static TClient Deliver<TClient>(TClient client, CancellationToken cancellationToken)
        where TClient : BaseClient
    {
        if (!cancellationToken.IsCancellationRequested)
        {
            return client;
        }

        client.Dispose();
        throw new OperationCanceledException(cancellationToken);
    }

    private static HostKeyVerificationException Failure(HostKeyVerification verification)
    {
        HostKeyFailure failure = verification.Status switch
        {
            HostKeyStatus.StoreError => HostKeyFailure.StoreError,
            HostKeyStatus.UnsupportedAlgorithm => HostKeyFailure.UnsupportedAlgorithm,
            _ => HostKeyFailure.NotVerified,
        };

        return new HostKeyVerificationException(failure, verification.Endpoint, verification);
    }

    private HostPublicKey? ReadKnownKey(HostEndpoint endpoint)
    {
        try
        {
            return _store.Find(endpoint);
        }
        catch (HostKeyStoreException ex)
        {
            throw new HostKeyVerificationException(HostKeyFailure.StoreError, endpoint, detail: ex.Message, innerException: ex);
        }
    }

    // Returns the key which is now saved as trusted, or throws.
    private HostPublicKey Confirm(HostKeyVerification rejection, CancellationToken cancellationToken)
    {
        HostPublicKey presented = rejection.PresentedKey!;

        PromptLock.Wait(cancellationToken);
        try
        {
            // Check again: an earlier question may already have covered this key.
            HostKeyVerification current = _verifier.Verify(rejection.Endpoint, presented);
            if (current.Status == HostKeyStatus.Match)
            {
                return presented;
            }

            if (current.Status is not (HostKeyStatus.New or HostKeyStatus.Changed))
            {
                throw Failure(current);
            }

            HostKeyDecision decision = _prompt.Confirm(
                new HostKeyPromptRequest(current.Endpoint, presented, current.KnownKey),
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (decision != HostKeyDecision.Trust)
            {
                HostKeyFailure failure = decision == HostKeyDecision.NoInteractiveUi
                    ? HostKeyFailure.NoInteractiveUi
                    : HostKeyFailure.RejectedByUser;
                throw new HostKeyVerificationException(failure, current.Endpoint, current);
            }

            Save(current, presented);
            return presented;
        }
        finally
        {
            PromptLock.Release();
        }
    }

    private void Save(HostKeyVerification verification, HostPublicKey key)
    {
        try
        {
            if (verification.KnownKey is null)
            {
                _store.Add(verification.Endpoint, key);
            }
            else
            {
                _store.Replace(verification.Endpoint, verification.KnownKey, key);
            }
        }
        catch (HostKeyStoreException ex)
        {
            throw new HostKeyVerificationException(HostKeyFailure.SaveFailed, verification.Endpoint, verification, ex.Message, ex);
        }

        _log?.Invoke($"SSH host key saved for {verification.Endpoint}: {key.KeyType} {key.Fingerprint}");
    }
}
