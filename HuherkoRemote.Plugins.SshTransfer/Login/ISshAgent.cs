using System.Collections.Generic;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>A program that keeps private keys and signs with them, such as Pageant.</summary>
internal interface ISshAgent
{
    /// <summary>The public keys, as the SSH protocol writes them. None if the agent does not run.</summary>
    /// <exception cref="SshAgentException">The agent runs but gives no useful answer.</exception>
    IReadOnlyList<byte[]> GetKeys(CancellationToken cancellationToken);

    /// <summary>The signature with the name of its algorithm, as the SSH protocol writes it. The agent may ask the user.</summary>
    /// <exception cref="SshAgentException">The agent did not sign.</exception>
    byte[] Sign(byte[] publicKey, byte[] data, uint flags, CancellationToken cancellationToken);
}
