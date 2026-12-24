using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>
/// Forwards TCP connections from the loopback interface to a server. A connection whose client has
/// sent a number of bytes is then closed, or stays open and is no longer forwarded. Host key
/// verification opens one connection to check the key and another one for the session, so every
/// connection is accepted.
/// </summary>
internal sealed class InterruptingProxy : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _connections = [];
    private readonly ManualResetEventSlim _disposed = new(false);
    private readonly string _host;
    private readonly int _port;
    private readonly long _limit;
    private readonly bool _stall;

    public InterruptingProxy(string host, int port, long limit, bool stall)
    {
        _host = host;
        _port = port;
        _limit = limit;
        _stall = stall;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(Accept) { IsBackground = true }.Start();
    }

    public int Port { get; }

    /// <summary>Set once the limit has been reached.</summary>
    public ManualResetEventSlim Interrupted { get; } = new(false);

    public void Dispose()
    {
        _disposed.Set();
        _listener.Stop();
        TcpClient[] open;
        lock (_connections)
        {
            open = _connections.ToArray();
        }

        Close(open);
    }

    private static void Close(params TcpClient[] connections)
    {
        foreach (TcpClient connection in connections)
        {
            connection.Close();
        }
    }

    private TcpClient Track(TcpClient connection)
    {
        lock (_connections)
        {
            _connections.Add(connection);
            if (_disposed.IsSet)
            {
                connection.Close();
            }
        }

        return connection;
    }

    private void Accept()
    {
        try
        {
            while (!_disposed.IsSet)
            {
                TcpClient client = Track(_listener.AcceptTcpClient());
                new Thread(() => Serve(client)) { IsBackground = true }.Start();
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // Stopping the listener ends the wait for the next connection.
            if (!_disposed.IsSet)
            {
                TestContext.Progress.WriteLine($"Proxy stopped accepting: {ex.Message}");
            }
        }
    }

    private void Serve(TcpClient client)
    {
        TcpClient server = Track(new TcpClient());
        try
        {
            server.Connect(_host, _port);
            NetworkStream fromClient = client.GetStream();
            NetworkStream fromServer = server.GetStream();
            new Thread(() =>
            {
                Forward(fromServer, fromClient, long.MaxValue);
                Close(client, server);
            }) { IsBackground = true }.Start();
            Forward(fromClient, fromServer, _limit);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            TestContext.Progress.WriteLine($"Proxy ended: {ex.Message}");
        }

        Close(client, server);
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
    }
}
