using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Tests.Load;

/// <summary>
/// A server on the loopback interface for many clients. It uses no thread per client, because the tests count the threads
/// of the process.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Func<Stream, Action, Task> _serve;
    private int _sessions;

    /// <param name="serve">Talks to one client until it is gone. Calls the action when the session is established.</param>
    private LoopbackServer(Func<Stream, Action, Task> serve)
    {
        _serve = serve;
        _listener.Start(512);
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptClientsAsync();
    }

    public int Port { get; }

    /// <summary>The number of clients that are connected now and got through the handshake.</summary>
    public int Sessions => Volatile.Read(ref _sessions);

    /// <summary>RFB 3.8 without a password. A request for the whole screen gets one filled rectangle.</summary>
    /// <param name="isChanging">Also answers every request for changes, with the whole screen.</param>
    public static LoopbackServer Vnc(bool isChanging = false) => new((stream, established) => ServeVncAsync(stream, established, isChanging));

    /// <summary>The same with a password. Any password is right for the first clients and wrong for those after them.</summary>
    public static LoopbackServer VncWithPassword(int acceptedClients)
    {
        int clients = 0;
        return new LoopbackServer((stream, established) => ServeVncAsync(stream, established, false, () => Interlocked.Increment(ref clients) <= acceptedClients));
    }

    /// <summary>Sends a line and then ignores what the client sends, for PuTTY in raw mode.</summary>
    public static LoopbackServer Raw() => new(ServeRawAsync);

    public void Dispose() => _listener.Dispose();

    private async Task AcceptClientsAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return; // The listener was stopped.
            }

            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        bool isSession = false;
        try
        {
            using (client)
            {
                await _serve(client.GetStream(), () =>
                {
                    isSession = true;
                    Interlocked.Increment(ref _sessions);
                }).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            // The client closed the connection. The program also opens one only to test the port.
        }
        finally
        {
            if (isSession)
                Interlocked.Decrement(ref _sessions);
        }
    }

    private static async Task ServeRawAsync(Stream stream, Action established)
    {
        await stream.WriteAsync("Load test\r\n"u8.ToArray()).ConfigureAwait(false);
        established();
        byte[] buffer = new byte[256];
        while (await stream.ReadAsync(buffer).ConfigureAwait(false) > 0)
        {
        }
    }

    private static async Task ServeVncAsync(Stream stream, Action established, bool isChanging, Func<bool> isPasswordRight = null)
    {
        const int width = 64, height = 48;
        await stream.WriteAsync("RFB 003.008\n"u8.ToArray()).ConfigureAwait(false);
        await ReadAsync(stream, 12).ConfigureAwait(false);
        await stream.WriteAsync(new byte[] { 1, (byte)(isPasswordRight == null ? 1 : 2) }).ConfigureAwait(false); // one security type: none or password
        await ReadAsync(stream, 1).ConfigureAwait(false);
        if (isPasswordRight != null)
        {
            await stream.WriteAsync(new byte[16]).ConfigureAwait(false);
            await ReadAsync(stream, 16).ConfigureAwait(false);
            if (!isPasswordRight())
            {
                await stream.WriteAsync((byte[])[0, 0, 0, 1, 0, 0, 0, 5, .. "wrong"u8]).ConfigureAwait(false);
                return;
            }
        }

        await stream.WriteAsync(new byte[4]).ConfigureAwait(false); // accepted
        await ReadAsync(stream, 1).ConfigureAwait(false);
        // Size; 32 bits per pixel, depth 24, little endian, true color, 8 bits per color at 16, 8 and 0, padding; name
        byte[] name = Encoding.ASCII.GetBytes("load");
        await stream.WriteAsync((byte[])[0, width, 0, height, 32, 24, 0, 1, 0, 255, 0, 255, 0, 255, 16, 8, 0, 0, 0, 0, 0, 0, 0, (byte)name.Length, .. name])
                    .ConfigureAwait(false);
        established();

        // One rectangle at 0, 0 in the encoding 0, raw
        byte[] screen = [0, 0, 0, 1, 0, 0, 0, 0, 0, width, 0, height, 0, 0, 0, 0, .. new byte[width * height * 4]];
        while (true)
        {
            switch ((await ReadAsync(stream, 1).ConfigureAwait(false))[0])
            {
                case 0: // SetPixelFormat
                    await ReadAsync(stream, 19).ConfigureAwait(false);
                    break;
                case 2: // SetEncodings
                    byte[] header = await ReadAsync(stream, 3).ConfigureAwait(false);
                    await ReadAsync(stream, 4 * (header[1] << 8 | header[2])).ConfigureAwait(false);
                    break;
                case 3: // FramebufferUpdateRequest. One for changes gets no answer if the screen never changes.
                    if ((await ReadAsync(stream, 9).ConfigureAwait(false))[0] == 0 || isChanging)
                        await stream.WriteAsync(screen).ConfigureAwait(false);
                    break;
                case 4: // KeyEvent
                    await ReadAsync(stream, 7).ConfigureAwait(false);
                    break;
                case 5: // PointerEvent
                    await ReadAsync(stream, 5).ConfigureAwait(false);
                    break;
                default:
                    throw new IOException("The client sent a message which this server does not know.");
            }
        }
    }

    private static async Task<byte[]> ReadAsync(Stream stream, int count)
    {
        byte[] bytes = new byte[count];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        return bytes;
    }
}
