using System;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>
/// The part of a SQL Server up to the login (MS-TDS): it offers encryption with a self-signed certificate and keeps
/// what the client sends to sign in. It then closes the connection, so that every attempt to connect fails.
/// </summary>
internal sealed class FakeSqlServer : IDisposable
{
    private const byte PreLogin = 0x12;
    private const byte Login7 = 0x10;

    private readonly TcpListener _listener;
    private readonly X509Certificate2 _certificate;

    public FakeSqlServer(IPAddress address)
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest request = new("CN=untrusted.example", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 created = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
        // Windows only uses a key that was imported
        _certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null);
        _listener = new TcpListener(address, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync();
    }

    public int Port { get; }
    public volatile int Connections;
    public byte? RequestedEncryption { get; private set; }
    public bool Encrypted { get; private set; }
    public Login ReceivedLogin { get; private set; }
    public string Failure { get; private set; } = "";

    public sealed record Login(string User, string Password, string Application, string Database, bool ReadOnlyIntent);

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); }
            catch (Exception) { return; }

            Connections++;
            using (client)
            {
                try { await AnswerAsync(client.GetStream()); }
                catch (Exception ex) when (ex is IOException or AuthenticationException or EndOfStreamException) { Failure = ex.Message; }
            }
        }
    }

    private async Task AnswerAsync(NetworkStream network)
    {
        (byte type, byte[] data) = await ReadMessageAsync(network);
        if (type != PreLogin) return;
        RequestedEncryption = EncryptionOf(data);

        // VERSION 16.0, ENCRYPTION on, end, then the values
        byte[] answer = [0, 0, 11, 0, 6, 1, 0, 17, 0, 1, 0xFF, 16, 0, 0, 0, 0, 0, 1];
        await WritePacketAsync(network, 4, answer);

        using HandshakeStream handshake = new(network);
        using SslStream tls = new(handshake, leaveInnerStreamOpen: true);
        // In TLS 1.3 the server would go on talking after the handshake, which TDS wraps differently.
        await tls.AuthenticateAsServerAsync(_certificate, false, SslProtocols.Tls12, false);
        handshake.Finished = true;
        Encrypted = tls.IsEncrypted;

        (type, data) = await ReadMessageAsync(tls);
        if (type == Login7) ReceivedLogin = ReadLogin(data);
    }

    private static byte EncryptionOf(byte[] data)
    {
        for (int i = 0; data[i] != 0xFF; i += 5)
            if (data[i] == 1)
                return data[BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 1))];
        return 0xFF;
    }

    private static Login ReadLogin(byte[] data)
    {
        byte[] password = Field(44);
        for (int i = 0; i < password.Length; i++)
        {
            int plain = password[i] ^ 0xA5;
            password[i] = (byte)((plain << 4) | (plain >> 4));
        }

        return new Login(Encoding.Unicode.GetString(Field(40)), Encoding.Unicode.GetString(password),
            Encoding.Unicode.GetString(Field(48)), Encoding.Unicode.GetString(Field(68)), (data[26] & 0x20) != 0);

        byte[] Field(int position)
        {
            int offset = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position));
            int characters = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 2));
            return data.AsSpan(offset, characters * 2).ToArray();
        }
    }

    private static async Task<(byte Type, byte[] Data)> ReadMessageAsync(Stream stream)
    {
        using MemoryStream message = new();
        byte[] header = new byte[8];
        do
        {
            await stream.ReadExactlyAsync(header);
            byte[] data = new byte[BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2)) - 8];
            await stream.ReadExactlyAsync(data);
            message.Write(data);
        } while ((header[1] & 1) == 0);

        return (header[0], message.ToArray());
    }

    private static async Task WritePacketAsync(Stream stream, byte type, ReadOnlyMemory<byte> data)
    {
        byte[] packet = new byte[8 + data.Length];
        packet[0] = type;
        packet[1] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)packet.Length);
        data.CopyTo(packet.AsMemory(8));
        await stream.WriteAsync(packet);
    }

    public void Dispose()
    {
        _listener.Stop();
        _certificate.Dispose();
    }

    /// <summary>During the handshake TDS puts the TLS records in packets of its own, later it does not.</summary>
    private sealed class HandshakeStream(NetworkStream network) : Stream
    {
        private MemoryStream _received = new();
        public bool Finished { get; set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
        {
            int read = await _received.ReadAsync(buffer, cancellationToken);
            if (read > 0) return read;
            if (Finished) return await network.ReadAsync(buffer, cancellationToken);
            _received = new MemoryStream((await ReadMessageAsync(network)).Data);
            return await _received.ReadAsync(buffer, cancellationToken);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
        {
            if (Finished) await network.WriteAsync(buffer, cancellationToken);
            else await WritePacketAsync(network, PreLogin, buffer);
        }

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override void Flush() { }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
