using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using HuherkoRemote.Tools;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools;

public class LocalPortListenersTests
{
    private const int Tunnel = 100;
    private const int Other = 200;

    [TestCase("127.0.0.1")]
    [TestCase("::1")]
    public void TheListenerOfThisProcessIsFound(string address)
    {
        using TcpListener listener = new(IPAddress.Parse(address), 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Assert.That(LocalPortListeners.GetState(port, Environment.ProcessId), Is.EqualTo(LocalPortState.Expected));
        Assert.That(LocalPortListeners.GetState(port, Environment.ProcessId + 1), Is.EqualTo(LocalPortState.Other));

        listener.Stop();
        Assert.That(LocalPortListeners.GetState(port, Environment.ProcessId), Is.EqualTo(LocalPortState.Free));
    }

    [Test]
    public void TheListenerOfAnotherProcessIsFound()
    {
        // The services of Windows always listen on some ports.
        LocalPortListeners.Listener other = LocalPortListeners.Read(AddressFamily.InterNetwork)
            .First(l => l.ProcessId != Environment.ProcessId && l.Address.Equals(IPAddress.Any));

        Assert.That(LocalPortListeners.GetState(other.Port, Environment.ProcessId), Is.EqualTo(LocalPortState.Other));
        Assert.That(() => Process.GetProcessById(other.ProcessId).Dispose(), Throws.Nothing);
    }

    [TestCase("127.0.0.1", Tunnel, "::1", Tunnel, LocalPortState.Expected)]
    [TestCase("0.0.0.0", Tunnel, "::", Tunnel, LocalPortState.Expected)]
    [TestCase("0.0.0.0", Tunnel, "127.0.0.1", Other, LocalPortState.Other)]
    [TestCase("127.0.0.1", Tunnel, "::1", Other, LocalPortState.Other)]
    [TestCase("127.0.0.1", Other, "::1", Tunnel, LocalPortState.Other)]
    [TestCase("127.0.0.1", Tunnel, "192.0.2.1", Other, LocalPortState.Expected)]
    [TestCase("192.0.2.1", Other, "192.0.2.2", Other, LocalPortState.Free)]
    public void EveryListenerThatLocalhostReachesHasToBeTheTunnel(string first, int firstProcess, string second, int secondProcess,
                                                                  object expected)
    {
        LocalPortListeners.Listener[] listeners =
        [
            new(IPAddress.Parse(first), 5000, firstProcess),
            new(IPAddress.Parse(second), 5000, secondProcess),
            new(IPAddress.Loopback, 5001, Other)
        ];

        Assert.That(LocalPortListeners.GetState(listeners, 5000, Tunnel), Is.EqualTo(expected));
    }
}
