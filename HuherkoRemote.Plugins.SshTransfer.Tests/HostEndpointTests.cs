using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
public class HostEndpointTests
{
    [TestCase("server.example.com", "server.example.com")]
    [TestCase("Server.Example.COM", "server.example.com")]
    [TestCase("server.example.com.", "server.example.com")]
    [TestCase("  server.example.com  ", "server.example.com")]
    [TestCase("host_1", "host_1")]
    [TestCase("localhost", "localhost")]
    [TestCase("bücher.example", "xn--bcher-kva.example")]
    [TestCase("XN--BCHER-KVA.example", "xn--bcher-kva.example")]
    [TestCase("192.0.2.10", "192.0.2.10")]
    [TestCase("2001:db8::1", "2001:db8::1")]
    [TestCase("2001:DB8:0:0:0:0:0:0001", "2001:db8::1")]
    [TestCase("[2001:db8::1]", "2001:db8::1")]
    [TestCase("::ffff:192.0.2.1", "::ffff:192.0.2.1")]
    [TestCase("fe80::1%12", "fe80::1%12")]
    [TestCase("[fe80::1%012]", "fe80::1%12")]
    [TestCase("fe80::1%eth0", "fe80::1%eth0")]
    public void HostIsCanonicalised(string input, string expected)
    {
        bool created = HostEndpoint.TryCreate(input, 22, out HostEndpoint endpoint, out string error);

        Assert.That(created, Is.True, error);
        Assert.That(endpoint.Host, Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase(null)]
    [TestCase("ho st")]
    [TestCase("host\tname")]
    [TestCase("host:22")]
    [TestCase("cafe:22")]
    [TestCase("ssh://host")]
    [TestCase("user@host")]
    [TestCase("host/path")]
    [TestCase("host\\path")]
    [TestCase("host,other")]
    [TestCase("*.example.com")]
    [TestCase("host?")]
    [TestCase("-host")]
    [TestCase("host-")]
    [TestCase("a..b")]
    [TestCase(".")]
    [TestCase("[example.com]")]
    [TestCase("[::1")]
    [TestCase("::1]")]
    [TestCase("[::1]:22")]
    [TestCase("[]")]
    [TestCase("fe80::1%")]
    [TestCase("2001:db8::zz")]
    [TestCase("127.1")]
    [TestCase("127.0.0.1.")]
    [TestCase("010.0.0.1")]
    [TestCase("256.0.0.1")]
    [TestCase("1.2.3.4.5")]
    [TestCase("2130706433")]
    [TestCase("0x7f000001")]
    [TestCase("host.123")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.example")]
    public void InvalidHostIsRejected(string input)
    {
        bool created = HostEndpoint.TryCreate(input, 22, out HostEndpoint endpoint, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(created, Is.False);
            Assert.That(endpoint, Is.Null);
            Assert.That(error, Is.Not.Empty);
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(65536)]
    [TestCase(int.MaxValue)]
    public void InvalidPortIsRejected(int port)
    {
        Assert.That(HostEndpoint.TryCreate("host", port, out _, out _), Is.False);
    }

    [TestCase(1)]
    [TestCase(22)]
    [TestCase(65535)]
    public void ValidPortIsKept(int port)
    {
        Assert.That(TestData.Endpoint("host", port).Port, Is.EqualTo(port));
    }

    [TestCase("Server.Example.COM")]
    [TestCase("server.example.com.")]
    public void DifferentSpellingsAreTheSameServer(string other)
    {
        Assert.That(TestData.Endpoint(other), Is.EqualTo(TestData.Endpoint("server.example.com")));
    }

    [Test]
    public void PortsAreNeverMerged()
    {
        Assert.That(TestData.Endpoint("host", 22), Is.Not.EqualTo(TestData.Endpoint("host", 2222)));
    }

    [Test]
    public void IPv6ZonesAreNotMerged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TestData.Endpoint("fe80::1%12"), Is.Not.EqualTo(TestData.Endpoint("fe80::1%13")));
            Assert.That(TestData.Endpoint("fe80::1%12"), Is.Not.EqualTo(TestData.Endpoint("fe80::1")));
        });
    }

    [Test]
    public void IPv4MappedAddressIsNotMergedWithIPv4()
    {
        Assert.That(TestData.Endpoint("::ffff:192.0.2.1"), Is.Not.EqualTo(TestData.Endpoint("192.0.2.1")));
    }

    [Test]
    public void ConnectHostKeepsTheEnteredNameWithoutBrackets()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TestData.Endpoint(" Server.Example. ").ConnectHost, Is.EqualTo("Server.Example."));
            Assert.That(TestData.Endpoint("[2001:db8::1]").ConnectHost, Is.EqualTo("2001:db8::1"));
            Assert.That(TestData.Endpoint("bücher.example").ConnectHost, Is.EqualTo("xn--bcher-kva.example"));
        });
    }

    [TestCase("host", 22, "host", "host:22")]
    [TestCase("host", 2222, "[host]:2222", "host:2222")]
    [TestCase("192.0.2.1", 22, "192.0.2.1", "192.0.2.1:22")]
    [TestCase("2001:db8::1", 22, "2001:db8::1", "[2001:db8::1]:22")]
    [TestCase("[2001:db8::1]", 2222, "[2001:db8::1]:2222", "[2001:db8::1]:2222")]
    public void StoreTokenRoundTrips(string host, int port, string token, string text)
    {
        HostEndpoint endpoint = TestData.Endpoint(host, port);

        Assert.Multiple(() =>
        {
            Assert.That(endpoint.StoreToken, Is.EqualTo(token));
            Assert.That(endpoint.ToString(), Is.EqualTo(text));
            Assert.That(HostEndpoint.TryParseStoreToken(token, out HostEndpoint parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(endpoint));
        });
    }

    [TestCase("[host]")]
    [TestCase("[host]:abc")]
    [TestCase("[host]:0")]
    [TestCase("[host]:-1")]
    [TestCase("[[host]]:22")]
    [TestCase("|1|c2FsdA==|aGFzaA==")]
    [TestCase("@cert-authority")]
    [TestCase("!host")]
    public void UnsupportedStoreTokenIsRejected(string token)
    {
        Assert.That(HostEndpoint.TryParseStoreToken(token, out _), Is.False);
    }
}
