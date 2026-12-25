using System;
using System.Linq;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection;

[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class QuickConnectAddressTests
{
    [TestCase("srv1", "", "srv1", 22)]
    [TestCase("srv1:2222", "", "srv1", 2222)]
    [TestCase("jan@srv1", "jan", "srv1", 22)]
    [TestCase(@"FIRMA\jan@srv1:2222", @"FIRMA\jan", "srv1", 2222)]
    [TestCase("jan@firma.example@srv1", "jan@firma.example", "srv1", 22)]
    [TestCase("jan@firma.example@srv1:2222", "jan@firma.example", "srv1", 2222)]
    [TestCase("192.0.2.1:2222", "", "192.0.2.1", 2222)]
    [TestCase("2001:db8::1", "", "2001:db8::1", 22)]
    [TestCase("[2001:db8::1]", "", "2001:db8::1", 22)]
    [TestCase("[2001:db8::1]:2222", "", "2001:db8::1", 2222)]
    [TestCase("jan@firma.example@[2001:db8::1]:2222", "jan@firma.example", "2001:db8::1", 2222)]
    [TestCase("fe80::1%5", "", "fe80::1%5", 22)]
    public void QuickConnectGoesToTheTypedHost(string text, string username, string host, int port)
    {
        ConnectionInfo info = Runtime.ConnectionsService.CreateQuickConnect(text, ProtocolType.SSH2);

        Assert.That(info, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(info.Hostname, Is.EqualTo(host));
            Assert.That(info.Username, Is.EqualTo(username));
            Assert.That(info.Port, Is.EqualTo(port));
        });
    }

    [TestCase("srv1:")]
    [TestCase("srv1:abc")]
    [TestCase("srv1:0")]
    [TestCase("srv1:65536")]
    [TestCase("srv1:22:33")]
    [TestCase("[2001:db8::1")]
    [TestCase("[2001:db8::1]22")]
    [TestCase("[2001:db8::1]:")]
    [TestCase("[srv1]:22")]
    public void UnclearAddressIsReportedInsteadOfGuessed(string text)
    {
        Assert.That(() => QuickConnectAddress.Parse(text), Throws.TypeOf<FormatException>());
        Assert.That(Runtime.ConnectionsService.CreateQuickConnect(text, ProtocolType.SSH2), Is.Null);

        IMessage message = Runtime.MessageCollector.Messages.Last(m => m.Text.StartsWith(Language.QuickConnectFailed));
        Assert.That(message.OnlyLog, Is.False);
    }

    [TestCase("srv1", null, "srv1")]
    [TestCase("srv1", 2222, "srv1:2222")]
    [TestCase("2001:db8::1", null, "2001:db8::1")]
    [TestCase("2001:db8::1", 2222, "[2001:db8::1]:2222")]
    public void HistoryEntryLeadsBackToTheSameAddress(string host, int? port, string expected)
    {
        string text = QuickConnectAddress.Format(host, port);

        Assert.That(text, Is.EqualTo(expected));
        Assert.That(QuickConnectAddress.Parse(text), Is.EqualTo(new QuickConnectAddress(string.Empty, host, port)));
    }
}
