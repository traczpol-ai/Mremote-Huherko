using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>Speaks the protocol of the SSH agents (draft-ietf-sshm-ssh-agent). It only lists keys and lets them sign.</summary>
internal sealed class SshAgentClient(IAgentTransport transport) : ISshAgent
{
    public const uint RsaSha256 = 2;
    public const uint RsaSha512 = 4;

    /// <summary>What OpenSSH and PuTTY accept as the longest message.</summary>
    public const int MaxMessage = 256 * 1024;

    private const byte RequestIdentities = 11;
    private const byte IdentitiesAnswer = 12;
    private const byte SignRequest = 13;
    private const byte SignResponse = 14;

    public IReadOnlyList<byte[]> GetKeys(CancellationToken cancellationToken)
    {
        if (Exchange(RequestIdentities, IdentitiesAnswer, [], cancellationToken) is not { } answer)
        {
            return [];
        }

        return Read(answer, (ref AgentMessageReader reader) =>
        {
            uint count = reader.ReadNumber();
            List<byte[]> keys = [];
            for (uint i = 0; i < count; i++)
            {
                keys.Add(reader.ReadString().ToArray());
                reader.ReadString(); // the comment
            }

            return keys;
        });
    }

    public byte[] Sign(byte[] publicKey, byte[] data, uint flags, CancellationToken cancellationToken)
    {
        byte[] request = new byte[(3 * sizeof(uint)) + publicKey.Length + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(request, publicKey.Length);
        publicKey.CopyTo(request, sizeof(uint));
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(sizeof(uint) + publicKey.Length), data.Length);
        data.CopyTo(request, (2 * sizeof(uint)) + publicKey.Length);
        BinaryPrimitives.WriteUInt32BigEndian(request.AsSpan(request.Length - sizeof(uint)), flags);

        byte[] answer = Exchange(SignRequest, SignResponse, request, cancellationToken) ?? throw new SshAgentException($"{transport.Name} is not running any longer.");
        return Read(answer, (ref AgentMessageReader reader) => reader.ReadString().ToArray());
    }

    private delegate T Reading<T>(ref AgentMessageReader reader);

    private T Read<T>(byte[] answer, Reading<T> read)
    {
        try
        {
            AgentMessageReader reader = new(answer);
            return read(ref reader);
        }
        catch (InvalidDataException ex)
        {
            throw new SshAgentException($"The answer of {transport.Name} is not valid.", ex);
        }
    }

    /// <returns>The answer after its type, or null if the agent does not run.</returns>
    private byte[]? Exchange(byte type, byte expected, byte[] content, CancellationToken cancellationToken)
    {
        byte[] message = new byte[sizeof(uint) + 1 + content.Length];
        BinaryPrimitives.WriteInt32BigEndian(message, 1 + content.Length);
        message[sizeof(uint)] = type;
        content.CopyTo(message, sizeof(uint) + 1);
        if (message.Length > MaxMessage)
        {
            throw new SshAgentException($"The request is too long for {transport.Name}.");
        }

        if (transport.Exchange(message, cancellationToken) is not { } answer)
        {
            return null;
        }

        if (answer.Length == 0 || answer[0] != expected)
        {
            throw new SshAgentException($"{transport.Name} refused the request.");
        }

        return answer[1..];
    }

    private ref struct AgentMessageReader(ReadOnlySpan<byte> message)
    {
        private ReadOnlySpan<byte> _rest = message;

        public uint ReadNumber() => BinaryPrimitives.ReadUInt32BigEndian(Take(sizeof(uint)));

        public ReadOnlySpan<byte> ReadString() => Take(ReadNumber());

        private ReadOnlySpan<byte> Take(uint length)
        {
            if (length > _rest.Length)
            {
                throw new InvalidDataException();
            }

            ReadOnlySpan<byte> taken = _rest[..(int)length];
            _rest = _rest[(int)length..];
            return taken;
        }
    }
}
