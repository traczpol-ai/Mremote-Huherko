using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Load;

[TestFixture]
[SupportedOSPlatform("windows")]
public class ATemporarySaveProfile : LoadTest
{
    [Test]
    public void Profile()
    {
        ConnectionInfo[] nodes = ConnectionTrees.ConnectionsOf(ConnectionTrees.Create(1000));
        var key = "mR3m".ConvertToSecureString();
        var crypto = new ConnectionsFileCryptoProviderFactory().Build();
        crypto.Encrypt("x", key);
        Time("profile", "encrypt x1000", 100, () => { for (int i = 0; i < 1000; i++) crypto.Encrypt("made-up", key); });
        var serializer = new XmlConnectionNodeSerializer30(crypto, key, new SaveFilter());
        XElement[] elements = null;
        Time("profile", "nodes to xml x1000", 100, () => elements = nodes.Select(serializer.Serialize).ToArray());
        Time("profile", "xml to text", 100, () => new XElement("r", elements).ToString());
        var times = typeof(ConnectionInfo).GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0).Select(p =>
        {
            var w = Stopwatch.StartNew();
            foreach (ConnectionInfo n in nodes) p.GetValue(n);
            return (p.Name, w.Elapsed.TotalMilliseconds);
        }).OrderByDescending(t => t.TotalMilliseconds).ToArray();
        foreach (var t in times.Take(8)) Report("profile", "getter " + t.Name + " x1000", t.TotalMilliseconds, "ms");
        Report("profile", "all getters x1000", times.Sum(t => t.TotalMilliseconds), "ms");
        Time("profile", "inherit getters x1000", 100, () => { foreach (var n in nodes) n.Inheritance.GetEnabledInheritanceProperties().Count(); });
    }
}
