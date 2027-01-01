using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>The pipe of the OpenSSH agent of Windows. The agent of 1Password uses the same one.</summary>
internal sealed class OpenSshAgentPipe(string pipeName = OpenSshAgentPipe.DefaultPipe) : IAgentTransport
{
    private const string DefaultPipe = "openssh-ssh-agent";
    private const int ConnectTimeout = 500;

    /// <summary>The agent may ask the user before it signs.</summary>
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromMinutes(2);

    public string Name => "The OpenSSH agent";

    public byte[]? Exchange(byte[] request, CancellationToken cancellationToken) => Task.Run(() => ExchangeAsync(request, cancellationToken), CancellationToken.None).GetAwaiter().GetResult();

    private async Task<byte[]?> ExchangeAsync(byte[] request, CancellationToken cancellationToken)
    {
        // The agent may find out who asks, but must not act as this user.
        await using NamedPipeClientStream pipe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try
        {
            await pipe.ConnectAsync(ConnectTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AnswerTimeout);
        try
        {
            await pipe.WriteAsync(request, timeout.Token);
            byte[] length = new byte[sizeof(uint)];
            await pipe.ReadExactlyAsync(length, timeout.Token);
            uint count = BinaryPrimitives.ReadUInt32BigEndian(length);
            if (count > SshAgentClient.MaxMessage)
            {
                throw new SshAgentException($"The answer of {Name} is not valid.");
            }

            byte[] answer = new byte[count];
            await pipe.ReadExactlyAsync(answer, timeout.Token);
            return answer;
        }
        catch (Exception ex) when (ex is IOException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new SshAgentException($"{Name} did not answer.", ex);
        }
    }
}
