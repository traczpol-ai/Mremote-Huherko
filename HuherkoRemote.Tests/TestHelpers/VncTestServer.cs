using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace HuherkoRemote.Tests.TestHelpers;

// Speaks as much of RFB 3.8 as a client needs to connect without a password. The desktop never changes:
// a request for the whole screen gets Messages the first time and then an update without rectangles, one for
// changes gets no answer.
internal sealed class VncTestServer : IDisposable
{
    public const int Width = 64;
    public const int Height = 48;
    public const string Name = "test desktop";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _clients = [];
    private readonly ManualResetEventSlim _sessionEnded = new(false);

    public VncTestServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(AcceptClients) { IsBackground = true }.Start();
    }

    public int Port { get; }

    // What the server says about itself. The defaults are true.
    public (ushort Width, ushort Height) AnnouncedSize { get; set; } = (Width, Height);
    public uint AnnouncedNameLength { get; set; } = (uint)Name.Length;

    // Messages of the server as they go over the network
    public byte[] Messages { get; set; } = EmptyUpdate;

    private static readonly byte[] EmptyUpdate = [0, 0, 0, 0];

    public static byte[] Update(params byte[][] rectangles) =>
        [0, 0, .. BigEndian((ushort)rectangles.Length), .. rectangles.SelectMany(rectangle => rectangle)];

    public static byte[] Rectangle(ushort x, ushort y, ushort width, ushort height, int encoding, params byte[] content) =>
        [.. BigEndian(x), .. BigEndian(y), .. BigEndian(width), .. BigEndian(height), .. BigEndian((uint)encoding), .. content];

    public static byte[] CutText(uint length, byte[] text) => [3, 0, 0, 0, .. BigEndian(length), .. text];

    public static byte[] BigEndian(ushort value) => [(byte)(value >> 8), (byte)value];

    public static byte[] BigEndian(uint value) => [.. BigEndian((ushort)(value >> 16)), .. BigEndian((ushort)value)];

    public void DropClients()
    {
        lock (_clients)
        {
            _clients.ForEach(client => client.Dispose());
            _clients.Clear();
        }
    }

    // A session starts with the handshake, so the connection which only tests the port is none.
    public bool WaitForEndOfSession(TimeSpan timeout) => _sessionEnded.Wait(timeout);

    public void Dispose()
    {
        _listener.Stop();
        DropClients();
    }

    private void AcceptClients()
    {
        try
        {
            while (true)
            {
                TcpClient client = _listener.AcceptTcpClient();
                lock (_clients)
                    _clients.Add(client);
                new Thread(() => Serve(client)) { IsBackground = true }.Start();
            }
        }
        catch (Exception)
        {
            // The listener was stopped.
        }
    }

    private void Serve(TcpClient client)
    {
        bool inSession = false;
        try
        {
            using NetworkStream stream = client.GetStream();
            ShakeHands(stream);
            inSession = true;
            while (true)
                AnswerMessage(stream);
        }
        catch (Exception)
        {
            // Either side closed the connection.
        }
        finally
        {
            client.Dispose();
            if (inSession)
                _sessionEnded.Set();
        }
    }

    private void ShakeHands(Stream stream)
    {
        stream.Write("RFB 003.008\n"u8);
        Read(stream, 12);
        stream.Write([1, 1]); // one security type: none
        Read(stream, 1);
        stream.Write([0, 0, 0, 0]); // accepted
        Read(stream, 1);
        stream.Write([.. BigEndian(AnnouncedSize.Width), .. BigEndian(AnnouncedSize.Height)]);
        // 32 bits per pixel, depth 24, little endian, true color, 8 bits per color at 16, 8 and 0, padding
        stream.Write([32, 24, 0, 1, 0, 255, 0, 255, 0, 255, 16, 8, 0, 0, 0, 0]);
        stream.Write(BigEndian(AnnouncedNameLength));
        stream.Write(Encoding.ASCII.GetBytes(Name));
    }

    private void AnswerMessage(Stream stream)
    {
        switch (Read(stream, 1)[0])
        {
            case 0: // SetPixelFormat
                Read(stream, 19);
                break;
            case 2: // SetEncodings
                byte[] header = Read(stream, 3);
                Read(stream, 4 * (header[1] << 8 | header[2]));
                break;
            case 3: // FramebufferUpdateRequest
                bool onlyChanges = Read(stream, 9)[0] != 0;
                if (!onlyChanges)
                {
                    stream.Write(Messages);
                    Messages = EmptyUpdate;
                }
                break;
            case 4: // KeyEvent
                Read(stream, 7);
                break;
            case 5: // PointerEvent
                Read(stream, 5);
                break;
            default:
                throw new InvalidDataException("The client sent a message which this server does not know.");
        }
    }

    private static byte[] Read(Stream stream, int count)
    {
        var bytes = new byte[count];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
