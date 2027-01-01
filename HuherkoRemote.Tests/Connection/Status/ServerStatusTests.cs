using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Connection.Status;
using HuherkoRemote.Container;
using HuherkoRemote.UI;
using NSubstitute;
using NUnit.Framework;
using ProtocolType = HuherkoRemote.Connection.Protocol.ProtocolType;

namespace HuherkoRemote.Tests.Connection.Status;

public class ServerStatusTests
{
    private static readonly ServerEndpoint A = new("a", 1);
    private static readonly ServerEndpoint B = new("b", 1);

    [TestCase(ProtocolType.RDP, true)]
    [TestCase(ProtocolType.VNC, true)]
    [TestCase(ProtocolType.SSH2, true)]
    [TestCase(ProtocolType.HTTPS, true)]
    [TestCase(ProtocolType.WinBox, true)]
    [TestCase(ProtocolType.PowerShell, false)]
    [TestCase(ProtocolType.WSL, false)]
    [TestCase(ProtocolType.Terminal, false)]
    [TestCase(ProtocolType.AnyDesk, false)]
    [TestCase(ProtocolType.IntApp, false)]
    public void OnlyAProtocolWithAPortIsChecked(ProtocolType protocol, bool isChecked) =>
        Assert.That(ServerEndpoint.Of(Server(info => info.Protocol = protocol)), Is.EqualTo(isChecked ? new ServerEndpoint("srv1.example", 4711) : null));

    [Test]
    public void AConnectionThatTakesAnotherWayIsNotChecked()
    {
        Assert.That(ServerEndpoint.Of(Server(info => info.SSHTunnelConnectionName = "jump host")), Is.Null);
        Assert.That(ServerEndpoint.Of(Server(info => info.RDGatewayUsageMethod = RDGatewayUsageMethod.Always)), Is.Null);
        Assert.That(ServerEndpoint.Of(Server(info => (info.Protocol, info.VNCProxyType) = (ProtocolType.VNC, ProtocolVNC.ProxyType.ProxySocks5))), Is.Null);
        Assert.That(ServerEndpoint.Of(new ContainerInfo { Hostname = "srv1.example", Port = 22 }), Is.Null);
        Assert.That(ServerEndpoint.Of(null), Is.Null);
    }

    [TestCase("", 22)]
    [TestCase("srv1.example/login", 443)]
    [TestCase("https://srv1.example", 443)]
    [TestCase("srv1.example", 0)]
    [TestCase("srv1.example", 70000)]
    public void WithoutAnAddressNothingIsChecked(string host, int port) =>
        Assert.That(ServerEndpoint.Of(Server(info => (info.Hostname, info.Port) = (host, port))), Is.Null);

    [Test]
    public async Task ThePortDecides()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Assert.That(await TcpProbe.CheckAsync("127.0.0.1", port, CancellationToken.None), Is.EqualTo(ServerStatus.Available));

        listener.Stop();
        Assert.That(await TcpProbe.CheckAsync("127.0.0.1", port, CancellationToken.None), Is.EqualTo(ServerStatus.Unavailable));
        // RFC 2606: this name never exists.
        Assert.That(await TcpProbe.CheckAsync("server.invalid", port, CancellationToken.None), Is.EqualTo(ServerStatus.Unknown));
    }

    [TestCase(SocketError.ConnectionRefused, ServerStatus.Unavailable)]
    [TestCase(SocketError.TimedOut, ServerStatus.Unavailable)]
    [TestCase(SocketError.NetworkUnreachable, ServerStatus.Unknown)]
    [TestCase(SocketError.NetworkDown, ServerStatus.Unknown)]
    [TestCase(SocketError.AccessDenied, ServerStatus.Unknown)]
    public void AProblemOfThisComputerSaysNothingAboutTheServer(SocketError error, ServerStatus expected) =>
        Assert.That(TcpProbe.StatusOf(error), Is.EqualTo(expected));

    [Test]
    public async Task OnlyAFewServersAreCheckedAtTheSameTime()
    {
        int now = 0, most = 0, all = 0;
        object gate = new();
        using ServerStatusMonitor monitor = new(() => Enumerable.Range(1, 50).SelectMany(i => new[] { new ServerEndpoint("server", i), new ServerEndpoint("server", i) }),
            async (_, _, token) =>
            {
                lock (gate) (all, most) = (all + 1, Math.Max(most, ++now));
                await Task.Delay(10, token);
                lock (gate) now--;
                return ServerStatus.Available;
            });

        await monitor.CheckOnceAsync(CancellationToken.None);

        Assert.That(all, Is.EqualTo(50), "Two connections to the same port need one check.");
        Assert.That(most, Is.GreaterThan(1).And.LessThanOrEqualTo(ServerStatusMonitor.MostAtOnce));
    }

    [Test]
    public async Task AStatusIsCheckedAgainWhenItIsOld([Values] bool isOld)
    {
        List<string> log = [];
        ServerStatus answer = ServerStatus.Available;
        int changes = 0;
        using ServerStatusMonitor monitor = new(() => [A, null], (host, _, _) =>
        {
            log.Add(host);
            return Task.FromResult(answer);
        }) { Lifetime = isOld ? TimeSpan.Zero : TimeSpan.FromHours(1) };
        monitor.Changed += () => changes++;
        Assert.That(monitor.StatusOf(A), Is.EqualTo(ServerStatus.Unknown));

        await monitor.CheckOnceAsync(CancellationToken.None);
        Assert.That((monitor.StatusOf(A), monitor.StatusOf(B), monitor.StatusOf(null), changes), Is.EqualTo((ServerStatus.Available, ServerStatus.Unknown, ServerStatus.Unknown, 1)));

        answer = ServerStatus.Unavailable;
        await monitor.CheckOnceAsync(CancellationToken.None);
        Assert.That((monitor.StatusOf(A), log.Count, changes), Is.EqualTo(isOld ? (ServerStatus.Unavailable, 2, 2) : (ServerStatus.Available, 1, 1)));
    }

    [Test]
    public async Task ARoundWaitsForTheOneBeforeAndStoppingForgetsTheResults()
    {
        int rounds = 0, checks = 0;
        TaskCompletionSource<ServerStatus> slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ServerStatusMonitor monitor = new(() =>
        {
            Interlocked.Increment(ref rounds);
            return [A, B];
        }, (host, _, token) =>
        {
            Interlocked.Increment(ref checks);
            return host == "a" ? Task.FromResult(ServerStatus.Available) : slow.Task.WaitAsync(token);
        }) { Lifetime = TimeSpan.Zero, Pause = TimeSpan.FromMilliseconds(1) };

        monitor.Start();
        monitor.Start();
        await Until(() => monitor.StatusOf(A) == ServerStatus.Available && Volatile.Read(ref checks) == 2);
        await Task.Delay(100);
        Assert.That((rounds, checks), Is.EqualTo((1, 2)));

        slow.SetResult(ServerStatus.Unavailable);
        await Until(() => Volatile.Read(ref rounds) > 2);
        monitor.Stop();
        await Task.Delay(50);
        int stopped = rounds;
        await Task.Delay(50);

        Assert.That(rounds, Is.EqualTo(stopped));
        Assert.That(monitor.StatusOf(A), Is.EqualTo(ServerStatus.Unknown));
    }

    [Test]
    public void TheIconShowsTheStatusUntilThereIsAConnection()
    {
        using StatusImageList images = new();
        ConnectionInfo info = new() { Icon = "Apple" };
        string plain = images.GetKey(info);
        Assert.That(plain, Is.Not.Empty, "The icon was not found.");

        ServerStatus status = ServerStatus.Unknown;
        images.StatusOf = _ => status;
        Assert.That(images.GetKey(info), Is.EqualTo(plain));
        status = ServerStatus.Available;
        string available = images.GetKey(info);
        status = ServerStatus.Unavailable;
        string unavailable = images.GetKey(info);

        string[] keys = [plain, available, unavailable];
        Assert.That(keys, Is.Unique);
        Assert.That(keys.Select(key => Pixels(images.ImageList.Images[key])), Is.Unique);

        info.OpenConnections.Add(Substitute.For<ProtocolBase>());
        Assert.That(keys, Does.Not.Contain(images.GetKey(info)));
    }

    [Test]
    public void ItIsTurnedOffByDefault() =>
        Assert.That(HuherkoRemote.Properties.Settings.Default.Properties["ShowServerStatus"].DefaultValue, Is.EqualTo("False"));

    private static ConnectionInfo Server(Action<ConnectionInfo> change)
    {
        ConnectionInfo info = new()
        {
            Hostname = " SRV1.example ", Protocol = ProtocolType.RDP, Port = 4711, SSHTunnelConnectionName = "",
            RDGatewayUsageMethod = RDGatewayUsageMethod.Never, VNCProxyType = ProtocolVNC.ProxyType.ProxyNone
        };
        change(info);
        return info;
    }

    private static string Pixels(Image image)
    {
        using Bitmap bitmap = new(image);
        return string.Join(',', Enumerable.Range(0, bitmap.Width * bitmap.Height).Select(i => bitmap.GetPixel(i % bitmap.Width, i / bitmap.Width).ToArgb()));
    }

    private static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.That(condition(), Is.True);
    }
}
