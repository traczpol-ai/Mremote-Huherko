using System;
using System.Globalization;
using System.Text;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

internal enum HostKeyFailure
{
    RejectedByUser,
    NoInteractiveUi,
    UnsupportedAlgorithm,
    StoreError,
    SaveFailed,
    KeyDiffersAfterConfirmation,
    NotVerified,
}

/// <summary>
/// The SSH connection was refused because of the host key. The message holds public data only.
/// </summary>
internal sealed class HostKeyVerificationException : Exception
{
    public HostKeyVerificationException(
        HostKeyFailure failure,
        HostEndpoint endpoint,
        HostKeyVerification? verification = null,
        string? detail = null,
        Exception? innerException = null)
        : base(BuildMessage(failure, endpoint, verification, detail ?? verification?.ErrorDetail), innerException)
    {
        Failure = failure;
        Endpoint = endpoint;
        Verification = verification;
    }

    public HostKeyFailure Failure { get; }

    public HostEndpoint Endpoint { get; }

    public HostKeyVerification? Verification { get; }

    private static string BuildMessage(HostKeyFailure failure, HostEndpoint endpoint, HostKeyVerification? verification, string? detail)
    {
        string reason = failure switch
        {
            HostKeyFailure.RejectedByUser => "the key was not trusted. No credentials were sent.",
            HostKeyFailure.NoInteractiveUi => "the key is not trusted and nobody could be asked to confirm it. No credentials were sent.",
            HostKeyFailure.UnsupportedAlgorithm => "the server presented an unsupported type of host key. No credentials were sent.",
            HostKeyFailure.StoreError => "the known-hosts file cannot be used. No credentials were sent.",
            HostKeyFailure.SaveFailed => "the key could not be saved, so it is not trusted. No credentials were sent.",
            HostKeyFailure.KeyDiffersAfterConfirmation => "the server did not present the confirmed key again. No credentials were sent.",
            _ => "the connection was not verified and has been closed.",
        };

        StringBuilder message = new("SSH host key verification failed: " + reason);
        message.AppendLine();
        message.Append(CultureInfo.InvariantCulture, $"Host: {endpoint.Host}, port: {endpoint.Port}");

        if (verification is not null)
        {
            message.AppendLine();
            message.Append(CultureInfo.InvariantCulture, $"Algorithm: {verification.Algorithm}, fingerprint: {verification.Fingerprint}, status: {verification.Status.ToString().ToUpperInvariant()}");

            if (verification.KnownKey is not null && verification.Status == HostKeyStatus.Changed)
            {
                message.AppendLine();
                message.Append(CultureInfo.InvariantCulture, $"Saved key: {verification.KnownKey.KeyType}, fingerprint: {verification.KnownKey.Fingerprint}");
            }
        }

        if (!string.IsNullOrEmpty(detail))
        {
            message.AppendLine();
            message.Append(detail);
        }

        return message.ToString();
    }
}
