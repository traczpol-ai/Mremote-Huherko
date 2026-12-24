using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>How the fake server answers an SFTP upload.</summary>
public enum FakeSftpBehaviour
{
    Succeed,
    RefuseOpen,
    FailWrite,
    FailClose,
    DropConnectionOnWrite,
}

/// <summary>
/// The SSH session channel and the part of SFTP version 3 which one upload needs. The uploaded
/// bytes are kept in memory.
/// </summary>
internal sealed class FakeSftpSession
{
    private const byte ChannelOpen = 90;
    private const byte ChannelOpenConfirmation = 91;
    private const byte ChannelData = 94;
    private const byte ChannelClose = 97;
    private const byte ChannelRequest = 98;
    private const byte ChannelSuccess = 99;

    private const byte Init = 1;
    private const byte Version = 2;
    private const byte Open = 3;
    private const byte Close = 4;
    private const byte Write = 6;
    private const byte RealPath = 16;
    private const byte Status = 101;
    private const byte FileHandle = 102;
    private const byte Name = 104;

    private const uint Ok = 0;
    private const uint PermissionDenied = 3;
    private const uint Failure = 4;
    private const uint Unsupported = 8;

    private readonly FakeSftpBehaviour _behaviour;
    private readonly Action<byte[]> _send;
    private readonly List<byte> _pending = [];
    private readonly MemoryStream _file = new();
    private uint _clientChannel;

    public FakeSftpSession(FakeSftpBehaviour behaviour, Action<byte[]> send)
    {
        _behaviour = behaviour;
        _send = send;
    }

    /// <summary>The bytes written to the remote file. Read it after the connection has ended.</summary>
    public byte[] ReceivedFile => _file.ToArray();

    /// <summary>Handles one SSH connection protocol message of an authenticated client.</summary>
    public void Handle(byte[] message)
    {
        WireReader reader = new(message, 1);
        switch (message[0])
        {
            case ChannelOpen:
                reader.Field(); // channel type
                _clientChannel = reader.UInt32();
                // A window so large that it never has to be adjusted.
                _send(Wire.Concat(
                    [ChannelOpenConfirmation],
                    Wire.UInt32(_clientChannel),
                    Wire.UInt32(0),
                    Wire.UInt32(0x40000000),
                    Wire.UInt32(32768)));
                break;
            case ChannelRequest:
                _send(Wire.Concat([ChannelSuccess], Wire.UInt32(_clientChannel)));
                break;
            case ChannelData:
                reader.UInt32(); // recipient channel
                _pending.AddRange(reader.Field());
                AnswerCompletePackets();
                break;
            case ChannelClose:
                _send(Wire.Concat([ChannelClose], Wire.UInt32(_clientChannel)));
                break;
        }
    }

    private void AnswerCompletePackets()
    {
        while (_pending.Count >= 4)
        {
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(CollectionsMarshal.AsSpan(_pending));
            if (_pending.Count - 4 < length)
            {
                return;
            }

            byte[] packet = _pending.GetRange(4, length).ToArray();
            _pending.RemoveRange(0, 4 + length);
            Answer(packet);
        }
    }

    private void Answer(byte[] packet)
    {
        if (packet[0] == Init)
        {
            Reply(Wire.Concat([Version], Wire.UInt32(3)));
            return;
        }

        WireReader reader = new(packet, 1);
        uint id = reader.UInt32();
        switch (packet[0])
        {
            case RealPath:
                string path = Encoding.UTF8.GetString(reader.Field());
                if (path == ".")
                {
                    path = "/synthetic";
                }

                // One name with a long name and empty attributes.
                Reply(Wire.Concat([Name], Wire.UInt32(id), Wire.UInt32(1), Wire.Field(path), Wire.Field(path), Wire.UInt32(0)));
                break;
            case Open:
                if (_behaviour == FakeSftpBehaviour.RefuseOpen)
                {
                    ReplyStatus(id, PermissionDenied);
                }
                else
                {
                    Reply(Wire.Concat([FileHandle], Wire.UInt32(id), Wire.Field("file")));
                }

                break;
            case Write:
                reader.Field(); // handle
                long offset = (long)reader.UInt64();
                byte[] data = reader.Field();
                if (_behaviour == FakeSftpBehaviour.DropConnectionOnWrite)
                {
                    throw new IOException("The fake server drops the connection.");
                }

                if (_behaviour == FakeSftpBehaviour.FailWrite)
                {
                    ReplyStatus(id, Failure);
                    break;
                }

                _file.Position = offset;
                _file.Write(data, 0, data.Length);
                ReplyStatus(id, Ok);
                break;
            case Close:
                ReplyStatus(id, _behaviour == FakeSftpBehaviour.FailClose ? Failure : Ok);
                break;
            default:
                ReplyStatus(id, Unsupported);
                break;
        }
    }

    private void ReplyStatus(uint id, uint code) => Reply(Wire.Concat(
        [Status],
        Wire.UInt32(id),
        Wire.UInt32(code),
        Wire.Field(code == Ok ? "OK" : "Synthetic failure"),
        Wire.Field("en")));

    private void Reply(byte[] sftpPacket) => _send(Wire.Concat(
        [ChannelData],
        Wire.UInt32(_clientChannel),
        Wire.Field(Wire.Field(sftpPacket))));
}
