using System;
using HuherkoRemote.Connection.Protocol.Http;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

public class HttpAddressTests
{
    [TestCase("intranet", 443, "https://intranet")]
    [TestCase("intranet", 8443, "https://intranet:8443")]
    [TestCase("intranet/", 8443, "https://intranet:8443/")]
    [TestCase("https://intranet", 8443, "https://intranet:8443")]
    [TestCase("HTTPS://intranet", 443, "https://intranet")]
    [TestCase("intranet/login", 443, "https://intranet/login")]
    [TestCase("intranet/login", 8443, "https://intranet:8443/login")]
    [TestCase("https://intranet/login/", 8443, "https://intranet:8443/login/")]
    [TestCase("intranet?id=1", 8443, "https://intranet:8443?id=1")]
    [TestCase("intranet/login?next=https://other/", 443, "https://intranet/login?next=https://other/")]
    [TestCase("intranet:9443/login", 443, "https://intranet:9443/login")]
    [TestCase("intranet:9443/login", 8443, "https://intranet:9443/login")]
    [TestCase("jan:m@intranet/login", 8443, "https://jan:m@intranet:8443/login")]
    [TestCase("192.0.2.1/a:b", 8443, "https://192.0.2.1:8443/a:b")]
    [TestCase("2001:db8::1", 443, "https://[2001:db8::1]")]
    [TestCase("2001:db8::1/login", 8443, "https://[2001:db8::1]:8443/login")]
    [TestCase("[2001:db8::1]", 8443, "https://[2001:db8::1]:8443")]
    [TestCase("[2001:db8::1]:9443", 443, "https://[2001:db8::1]:9443")]
    public void PortGoesBetweenHostAndPath(string hostname, int port, string expected)
    {
        string url = HttpAddress.Build("https", hostname, port, 443);

        Assert.That(url, Is.EqualTo(expected));
        Assert.That(Uri.IsWellFormedUriString(url, UriKind.Absolute), Is.True);
    }

    [TestCase("intranet", 80, "http://intranet")]
    [TestCase("intranet/login", 443, "http://intranet:443/login")]
    public void HttpHasItsOwnDefaultPort(string hostname, int port, string expected)
    {
        Assert.That(HttpAddress.Build("http", hostname, port, 80), Is.EqualTo(expected));
    }
}
