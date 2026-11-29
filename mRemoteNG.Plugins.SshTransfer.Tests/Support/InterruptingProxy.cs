using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;

namespace mRemoteNG.Plugins.SshTransfer.Tests.Support;

/// <summary>
/// Forwards one TCP connection from the loopback interface to a server and, after a number of bytes
/// from the client, either closes it or stops forwarding while keeping it open.
/// </summary>
internal sealed class InterruptingProxy : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly TcpClient _server = new();
    private readonly ManualResetEventSlim _disposed = new(false);
    private readonly string _host;
    private readonly int _port;
    private readonly long _limit;
    private readonly bool _stall;
    private TcpClient _client;

    public InterruptingProxy(string host, int port, long limit, bool stall)
    {
        _host = host;
        _port = port;
        _limit = limit;
        _stall = stall;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(Serve) { IsBackground = true }.Start();
    }

    public int Port { get; }

    /// <summary>Set once the limit has been reached.</summary>
    public ManualResetEventSlim Interrupted { get; } = new(false);

    public void Dispose()
    {
        _disposed.Set();
        _listener.Stop();
        Close();
    }

    private void Close()
    {
        _client?.Close();
        _server.Close();
    }

    private void Serve()
    {
        try
        {
            _client = _listener.AcceptTcpClient();
            _server.Connect(_host, _port);
            NetworkStream client = _client.GetStream();
            NetworkStream server = _server.GetStream();
            new Thread(() => Forward(server, client, long.MaxValue)) { IsBackground = true }.Start();
            Forward(client, server, _limit);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            TestContext.Progress.WriteLine($"Proxy ended: {ex.Message}");
            Close();
        }
    }

    private void Forward(NetworkStream from, NetworkStream to, long limit)
    {
        byte[] buffer = new byte[16 * 1024];
        long forwarded = 0;
        try
        {
            int read;
            while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
            {
                to.Write(buffer, 0, read);
                forwarded += read;
                if (forwarded >= limit)
                {
                    Interrupted.Set();
                    if (_stall)
                    {
                        _disposed.Wait();
                    }

                    break;
                }
            }
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)
        {
            TestContext.Progress.WriteLine($"Proxy direction ended: {ex.Message}");
        }

        Close();
    }
}
