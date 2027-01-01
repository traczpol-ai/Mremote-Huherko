using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Security;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>One key of an SSH agent, for SSH.NET.</summary>
internal sealed class AgentKeySource : IPrivateKeySource
{
    private AgentKeySource(IReadOnlyCollection<HostAlgorithm> algorithms) => HostKeyAlgorithms = algorithms;

    public IReadOnlyCollection<HostAlgorithm> HostKeyAlgorithms { get; }

    /// <returns>Null for a kind of key that is not supported.</returns>
    public static AgentKeySource? Create(ISshAgent agent, byte[] publicKey, CancellationToken cancellationToken)
    {
        string type = FirstText(publicKey);
        (string Name, uint Flags)[] algorithms = type switch
        {
            // A signature with SHA-1 is refused by every current server.
            "ssh-rsa" => [("rsa-sha2-512", SshAgentClient.RsaSha512), ("rsa-sha2-256", SshAgentClient.RsaSha256)],
            "ssh-ed25519" or "ecdsa-sha2-nistp256" or "ecdsa-sha2-nistp384" or "ecdsa-sha2-nistp521" => [(type, 0)],
            _ => [],
        };
        return algorithms.Length == 0
            ? null
            : new AgentKeySource(algorithms.Select(algorithm => new Algorithm(algorithm.Name, algorithm.Flags, agent, publicKey, cancellationToken)).ToArray());
    }

    /// <summary>A public key and a signature both begin with the name of their algorithm.</summary>
    private static string FirstText(ReadOnlySpan<byte> data)
    {
        if (data.Length < sizeof(uint))
        {
            return string.Empty;
        }

        uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data);
        return length > data.Length - sizeof(uint) ? string.Empty : Encoding.ASCII.GetString(data.Slice(sizeof(uint), (int)length));
    }

    private sealed class Algorithm(string name, uint flags, ISshAgent agent, byte[] publicKey, CancellationToken cancellationToken) : HostAlgorithm(name)
    {
        public override byte[] Data => publicKey;

        public override byte[] Sign(byte[] data)
        {
            byte[] signature = agent.Sign(publicKey, data, flags, cancellationToken);

            // An old agent ignores the flags and signs with SHA-1.
            return FirstText(signature) == Name ? signature : throw new SshAgentException($"The SSH agent cannot sign with {Name}.");
        }

        public override bool VerifySignature(byte[] data, byte[] signature) => throw new NotSupportedException();
    }
}
