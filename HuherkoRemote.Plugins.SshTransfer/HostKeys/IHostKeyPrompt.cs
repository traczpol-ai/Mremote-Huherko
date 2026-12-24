using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

internal enum HostKeyDecision
{
    /// <summary>The default: do not trust the key.</summary>
    Reject = 0,

    /// <summary>Save the presented key as the trusted key of the server.</summary>
    Trust,

    /// <summary>Nobody could be asked. The key is not trusted.</summary>
    NoInteractiveUi,
}

/// <summary>A question about a new key, or about a key which differs from <see cref="KnownKey"/>.</summary>
internal sealed record HostKeyPromptRequest(HostEndpoint Endpoint, HostPublicKey PresentedKey, HostPublicKey? KnownKey)
{
    public bool IsChanged => KnownKey is not null;
}

/// <summary>Asks the user. Implementations do not read or write the host key store.</summary>
internal interface IHostKeyPrompt
{
    HostKeyDecision Confirm(HostKeyPromptRequest request, CancellationToken cancellationToken);
}
