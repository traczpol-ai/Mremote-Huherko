using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>Carries the messages of an SSH agent. Each begins with its length.</summary>
internal interface IAgentTransport
{
    /// <summary>The name of the agent for messages.</summary>
    string Name { get; }

    /// <returns>The answer, or null if the agent does not run.</returns>
    /// <exception cref="SshAgentException">The agent did not answer.</exception>
    byte[]? Exchange(byte[] request, CancellationToken cancellationToken);
}
