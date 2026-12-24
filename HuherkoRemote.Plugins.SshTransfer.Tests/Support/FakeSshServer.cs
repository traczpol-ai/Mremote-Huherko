using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using BcBigInteger = Org.BouncyCastle.Math.BigInteger;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>
/// The part of an SSH server which is needed to observe a client up to user authentication:
/// version exchange, diffie-hellman-group14-sha256, aes128-ctr, hmac-sha2-256 and password
/// authentication. It records what each connection sent. It listens on the loopback interface only.
/// With <see cref="Sftp"/> set it also takes SFTP uploads from an authenticated client.
/// </summary>
internal sealed class FakeSshServer : IDisposable
{
    private readonly object _sync = new();
    private readonly TcpListener _listener;
    private readonly List<FakeSshConnection> _connections = [];
    private volatile FakeHostKey _hostKey;

    public FakeSshServer(FakeHostKey hostKey)
    {
        _hostKey = hostKey;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(AcceptLoop) { IsBackground = true }.Start();
    }

    public int Port { get; }

    /// <summary>The host key of connections accepted from now on.</summary>
    public FakeHostKey HostKey
    {
        get => _hostKey;
        set => _hostKey = value;
    }

    public bool AcceptPassword { get; set; }

    /// <summary>How connections accepted from now on answer an SFTP upload; null means no SFTP.</summary>
    public FakeSftpBehaviour? Sftp { get; set; }

    /// <summary>True if any connection has sent an authentication request so far.</summary>
    public bool SawAuthentication
    {
        get
        {
            lock (_sync)
            {
                return _connections.Any(connection => connection.AuthenticationRequests > 0);
            }
        }
    }

    /// <summary>All connections, after each of them has ended.</summary>
    public IReadOnlyList<FakeSshConnection> CompletedConnections()
    {
        FakeSshConnection[] connections;
        lock (_sync)
        {
            connections = _connections.ToArray();
        }

        foreach (FakeSshConnection connection in connections)
        {
            if (!connection.Finished.Wait(TimeSpan.FromSeconds(20)))
            {
                throw new TimeoutException("A connection to the fake SSH server did not end.");
            }

            if (connection.Failure is not null)
            {
                throw new InvalidOperationException("The fake SSH server failed.", connection.Failure);
            }
        }

        return connections.ToList();
    }

    public void Dispose() => _listener.Stop();

    private void AcceptLoop()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = _listener.AcceptTcpClient();
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            FakeSshConnection connection = new(_hostKey, AcceptPassword, Sftp);
            lock (_sync)
            {
                _connections.Add(connection);
            }

            new Thread(() => connection.Run(client)) { IsBackground = true }.Start();
        }
    }
}

internal sealed class FakeSshConnection
{
    private const byte Disconnect = 1;
    private const byte ServiceRequest = 5;
    private const byte ServiceAccept = 6;
    private const byte KexInit = 20;
    private const byte NewKeys = 21;
    private const byte KexDhInit = 30;
    private const byte KexDhReply = 31;
    private const byte UserAuthRequest = 50;
    private const byte UserAuthFailure = 51;
    private const byte UserAuthSuccess = 52;
    private const string ServerVersion = "SSH-2.0-FakeSshServer";

    private readonly FakeHostKey _hostKey;
    private readonly bool _acceptPassword;
    private readonly List<string> _passwords = [];
    private NetworkStream _stream;
    private CtrCipher _receiveCipher;
    private CtrCipher _sendCipher;
    private byte[] _receiveMacKey;
    private byte[] _sendMacKey;
    private uint _receiveSequence;
    private uint _sendSequence;
    private volatile bool _sentNewKeys;
    private bool _authenticated;
    private volatile int _authenticationRequests;

    public FakeSshConnection(FakeHostKey hostKey, bool acceptPassword, FakeSftpBehaviour? sftpBehaviour)
    {
        _hostKey = hostKey;
        _acceptPassword = acceptPassword;
        if (sftpBehaviour is FakeSftpBehaviour behaviour)
        {
            Sftp = new FakeSftpSession(behaviour, SendPacket);
        }
    }

    /// <summary>The SFTP part of the connection, if the server offers SFTP.</summary>
    public FakeSftpSession Sftp { get; }

    public ManualResetEventSlim Finished { get; } = new(false);

    public Exception Failure { get; private set; }

    /// <summary>The client accepted the host key and switched to encryption.</summary>
    public bool ClientSentNewKeys => _sentNewKeys;

    public int AuthenticationRequests => _authenticationRequests;

    public int PasswordCount
    {
        get
        {
            lock (_passwords)
            {
                return _passwords.Count;
            }
        }
    }

    public bool ReceivedPassword(string password)
    {
        lock (_passwords)
        {
            return _passwords.Contains(password);
        }
    }

    public void Run(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.ReceiveTimeout = 15000;
                _stream = client.GetStream();
                Serve();
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            // The client closed the connection.
        }
        catch (Exception ex)
        {
            Failure = ex;
        }
        finally
        {
            Finished.Set();
        }
    }

    private void Serve()
    {
        byte[] greeting = Encoding.ASCII.GetBytes(ServerVersion + "\r\n");
        _stream.Write(greeting, 0, greeting.Length);
        string clientVersion = ReadLine();

        byte[] serverInit = Wire.Concat(
            [KexInit],
            RandomNumberGenerator.GetBytes(16),
            Wire.Field("diffie-hellman-group14-sha256"),
            Wire.Field(_hostKey.Algorithm),
            Wire.Field("aes128-ctr"),
            Wire.Field("aes128-ctr"),
            Wire.Field("hmac-sha2-256"),
            Wire.Field("hmac-sha2-256"),
            Wire.Field("none"),
            Wire.Field("none"),
            Wire.Field(string.Empty),
            Wire.Field(string.Empty),
            [0],
            Wire.UInt32(0));
        SendPacket(serverInit);

        byte[] clientInit = Expect(KexInit);
        byte[] dhInit = Expect(KexDhInit);

        byte[] e = new WireReader(dhInit, 1).Field();
        DHParameters group = DHStandardGroups.rfc3526_2048;
        BcBigInteger secret = new(1, RandomNumberGenerator.GetBytes(32));
        byte[] f = group.G.ModPow(secret, group.P).ToByteArray();
        byte[] sharedKey = new BcBigInteger(e).ModPow(secret, group.P).ToByteArray();

        byte[] hash = SHA256.HashData(Wire.Concat(
            Wire.Field(clientVersion),
            Wire.Field(ServerVersion),
            Wire.Field(clientInit),
            Wire.Field(serverInit),
            Wire.Field(_hostKey.Blob),
            Wire.Field(e),
            Wire.Field(f),
            Wire.Field(sharedKey)));

        SendPacket(Wire.Concat([KexDhReply], Wire.Field(_hostKey.Blob), Wire.Field(f), Wire.Field(_hostKey.Sign(hash))));
        SendPacket([NewKeys]);

        // A client which refuses the host key sends at most a disconnect message and closes.
        byte[] message = ReadPacket();
        while (message[0] != NewKeys)
        {
            if (message[0] != Disconnect)
            {
                throw new InvalidDataException($"Unexpected message {message[0]} before NEWKEYS.");
            }

            message = ReadPacket();
        }

        _sentNewKeys = true;

        byte[] Derive(char letter) => SHA256.HashData(Wire.Concat(Wire.Field(sharedKey), hash, [(byte)letter], hash));
        _receiveCipher = new CtrCipher(Derive('C')[..16], Derive('A')[..16]);
        _sendCipher = new CtrCipher(Derive('D')[..16], Derive('B')[..16]);
        _receiveMacKey = Derive('E');
        _sendMacKey = Derive('F');

        Expect(ServiceRequest);
        SendPacket(Wire.Concat([ServiceAccept], Wire.Field("ssh-userauth")));

        while (true)
        {
            message = ReadPacket();
            if (message[0] != UserAuthRequest)
            {
                if (Sftp is not null && _authenticated)
                {
                    Sftp.Handle(message);
                }

                continue;
            }

            WireReader reader = new(message, 1);
            reader.Field(); // user name
            reader.Field(); // service
            string method = Encoding.ASCII.GetString(reader.Field());
            bool password = method == "password";
            if (password)
            {
                reader.Byte(); // "change password" flag
                string value = Encoding.UTF8.GetString(reader.Field());
                lock (_passwords)
                {
                    _passwords.Add(value);
                }
            }

            _authenticationRequests++;
            _authenticated = password && _acceptPassword;
            SendPacket(_authenticated
                ? [UserAuthSuccess]
                : Wire.Concat([UserAuthFailure], Wire.Field("password"), [0]));
        }
    }

    private byte[] Expect(byte number)
    {
        byte[] message = ReadPacket();
        if (message[0] == Disconnect)
        {
            throw new IOException("The client disconnected.");
        }

        if (message[0] != number)
        {
            throw new InvalidDataException($"Expected message {number}, received {message[0]}.");
        }

        return message;
    }

    private string ReadLine()
    {
        StringBuilder line = new();
        while (true)
        {
            byte value = ReadExactly(1)[0];
            if (value == '\n')
            {
                return line.ToString().TrimEnd('\r');
            }

            line.Append((char)value);
        }
    }

    private byte[] ReadExactly(int count)
    {
        byte[] buffer = new byte[count];
        _stream.ReadExactly(buffer);
        return buffer;
    }

    private byte[] ReadPacket()
    {
        byte[] packet;
        if (_receiveCipher is null)
        {
            byte[] header = ReadExactly(4);
            packet = Wire.Concat(header, ReadExactly(CheckedLength(header)));
        }
        else
        {
            byte[] first = _receiveCipher.Transform(ReadExactly(16));
            int length = CheckedLength(first);
            packet = Wire.Concat(first, _receiveCipher.Transform(ReadExactly(length + 4 - 16)));
            byte[] mac = ReadExactly(32);
            byte[] expected = HMACSHA256.HashData(_receiveMacKey, Wire.Concat(Wire.UInt32(_receiveSequence), packet));
            if (!mac.SequenceEqual(expected))
            {
                throw new InvalidDataException("The message authentication code of a client packet is wrong.");
            }
        }

        _receiveSequence++;
        int padding = packet[4];
        return packet[5..(packet.Length - padding)];
    }

    private static int CheckedLength(byte[] header)
    {
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length < 12 || length > 35000)
        {
            throw new InvalidDataException("Invalid packet length.");
        }

        return (int)length;
    }

    private void SendPacket(byte[] payload)
    {
        int block = _sendCipher is null ? 8 : 16;
        int padding = block - ((payload.Length + 5) % block);
        if (padding < 4)
        {
            padding += block;
        }

        byte[] packet = Wire.Concat(
            Wire.UInt32((uint)(payload.Length + 1 + padding)),
            [(byte)padding],
            payload,
            new byte[padding]);

        byte[] data = _sendCipher is null
            ? packet
            : Wire.Concat(
                _sendCipher.Transform(packet),
                HMACSHA256.HashData(_sendMacKey, Wire.Concat(Wire.UInt32(_sendSequence), packet)));

        _stream.Write(data, 0, data.Length);
        _sendSequence++;
    }

    private sealed class CtrCipher
    {
        private readonly Aes _aes = Aes.Create();
        private readonly byte[] _counter;
        private byte[] _keyStream = [];
        private int _used;

        public CtrCipher(byte[] key, byte[] initialCounter)
        {
            _aes.Key = key;
            _counter = initialCounter;
        }

        public byte[] Transform(byte[] input)
        {
            byte[] output = new byte[input.Length];
            for (int i = 0; i < input.Length; i++)
            {
                if (_used == _keyStream.Length)
                {
                    _keyStream = _aes.EncryptEcb(_counter, PaddingMode.None);
                    _used = 0;
                    for (int j = _counter.Length - 1; j >= 0; j--)
                    {
                        if (++_counter[j] != 0)
                        {
                            break;
                        }
                    }
                }

                output[i] = (byte)(input[i] ^ _keyStream[_used++]);
            }

            return output;
        }
    }
}

/// <summary>A host key generated for one test run.</summary>
internal sealed class FakeHostKey
{
    private readonly Func<byte[], byte[]> _sign;

    private FakeHostKey(string algorithm, byte[] blob, Func<byte[], byte[]> sign)
    {
        Algorithm = algorithm;
        Blob = blob;
        _sign = sign;
    }

    /// <summary>The host key algorithm the fake server offers.</summary>
    public string Algorithm { get; }

    /// <summary>The public key in wire format.</summary>
    public byte[] Blob { get; }

    public byte[] Sign(byte[] data) => _sign(data);

    public static FakeHostKey CreateEd25519()
    {
        Ed25519PrivateKeyParameters privateKey = new(new SecureRandom());
        byte[] blob = Wire.Concat(Wire.Field("ssh-ed25519"), Wire.Field(privateKey.GeneratePublicKey().GetEncoded()));
        return new FakeHostKey("ssh-ed25519", blob, data =>
        {
            Ed25519Signer signer = new();
            signer.Init(true, privateKey);
            signer.BlockUpdate(data, 0, data.Length);
            return Wire.Concat(Wire.Field("ssh-ed25519"), Wire.Field(signer.GenerateSignature()));
        });
    }

    public static FakeHostKey CreateEcdsa()
    {
        ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new FakeHostKey("ecdsa-sha2-nistp256", EcdsaBlob(ecdsa, "nistp256"), data =>
        {
            byte[] signature = ecdsa.SignData(data, HashAlgorithmName.SHA256); // r || s
            byte[] pair = Wire.Concat(Wire.MpInt(signature[..32]), Wire.MpInt(signature[32..]));
            return Wire.Concat(Wire.Field("ecdsa-sha2-nistp256"), Wire.Field(pair));
        });
    }

    public static FakeHostKey CreateRsa()
    {
        RSA rsa = RSA.Create(2048);
        RSAParameters parameters = rsa.ExportParameters(false);
        byte[] blob = Wire.Concat(Wire.Field("ssh-rsa"), Wire.MpInt(parameters.Exponent), Wire.MpInt(parameters.Modulus));
        return new FakeHostKey("rsa-sha2-256", blob, data => Wire.Concat(
            Wire.Field("rsa-sha2-256"),
            Wire.Field(rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))));
    }

    public static byte[] EcdsaBlob(ECDsa ecdsa, string curve)
    {
        ECParameters parameters = ecdsa.ExportParameters(false);
        byte[] point = Wire.Concat([4], parameters.Q.X, parameters.Q.Y);
        return Wire.Concat(Wire.Field("ecdsa-sha2-" + curve), Wire.Field(curve), Wire.Field(point));
    }
}

/// <summary>SSH wire encoding.</summary>
internal static class Wire
{
    public static byte[] Concat(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    public static byte[] UInt32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    public static byte[] Field(byte[] value) => Concat(UInt32((uint)value.Length), value);

    public static byte[] Field(string value) => Field(Encoding.ASCII.GetBytes(value));

    public static byte[] MpInt(byte[] unsignedBigEndian)
    {
        byte[] value = unsignedBigEndian.SkipWhile(b => b == 0).ToArray();
        return value.Length > 0 && value[0] >= 0x80 ? Field(Concat([0], value)) : Field(value);
    }
}

internal sealed class WireReader
{
    private readonly byte[] _data;
    private int _offset;

    public WireReader(byte[] data, int offset)
    {
        _data = data;
        _offset = offset;
    }

    public byte Byte() => _data[_offset++];

    public uint UInt32()
    {
        uint value = BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(_offset, 4));
        _offset += 4;
        return value;
    }

    public ulong UInt64()
    {
        ulong value = BinaryPrimitives.ReadUInt64BigEndian(_data.AsSpan(_offset, 8));
        _offset += 8;
        return value;
    }

    public byte[] Field()
    {
        int length = (int)BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(_offset, 4));
        byte[] value = _data.AsSpan(_offset + 4, length).ToArray();
        _offset += 4 + length;
        return value;
    }
}
