using System;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using Microsoft.Win32;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Import;

public class RegistryImporterTests
{
    private string _keyPath;

    [SetUp]
    public void SetUp() => _keyPath = @"Software\HuherkoRemoteTests\" + Guid.NewGuid().ToString("N");

    [TearDown]
    public void TearDown() => Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);

    private void AddSession(string keyName, string protocol, object port, string hostname = "srv.example")
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath + "\\" + keyName);
        key.SetValue("HostName", hostname);
        if (protocol != null) key.SetValue("Protocol", protocol);
        if (port != null) key.SetValue("PortNumber", port);
        key.SetValue("UserName", "jan");
    }

    private ConnectionInfo[] Import()
    {
        ContainerInfo destination = new();
        RegistryImporter.Import(_keyPath, destination);
        return ((ContainerInfo)destination.Children.Single()).Children.ToArray();
    }

    [TestCase("ssh", 2222, ProtocolType.SSH2, 2222)]
    [TestCase("telnet", 2323, ProtocolType.Telnet, 2323)]
    [TestCase("rlogin", 5130, ProtocolType.Rlogin, 5130)]
    [TestCase("raw", 9100, ProtocolType.RAW, 9100)]
    [TestCase(null, null, ProtocolType.SSH2, 22)]
    [TestCase("ssh", 0, ProtocolType.SSH2, 22)]
    [TestCase("telnet", null, ProtocolType.Telnet, 23)]
    public void PortAndProtocolComeFromTheSession(string puttyProtocol, int? puttyPort, ProtocolType protocol, int port)
    {
        AddSession("srv", puttyProtocol, puttyPort);

        ConnectionInfo connection = Import().Single();

        Assert.Multiple(() =>
        {
            Assert.That(connection.Protocol, Is.EqualTo(protocol));
            Assert.That(connection.Port, Is.EqualTo(port));
            Assert.That(connection.Hostname, Is.EqualTo("srv.example"));
            Assert.That(connection.Username, Is.EqualTo("jan"));
        });
    }

    [Test]
    public void SessionNameIsTheOneThatPuttyShows()
    {
        AddSession("My%20server%20%2B+1", "ssh", 22);
        AddSession("Copy%20of%20Default%20Settings", "ssh", 22);
        AddSession("Default%20Settings", "ssh", 22);

        Assert.That(Import().Select(connection => connection.Name),
                    Is.EquivalentTo(new[] { "My server ++1", "Copy of Default Settings" }));
    }

    [TestCase("za%C5%BC%C3%B3%C5%82%C4%87", "zażółć")]
    [TestCase("100%", "100%")]
    public void NameIsDecodedFromUtf8(string keyName, string expected)
    {
        Assert.That(RegistryImporter.DecodeSessionName(keyName), Is.EqualTo(expected));
    }

    [Test]
    public void NameInTheAnsiCodePageHasNoReplacementCharacter()
    {
        // 0xF3 alone is not UTF-8. In the code pages of Western and Central Europe it is an o with an acute accent.
        Assert.That(RegistryImporter.DecodeSessionName("biur%F3"), Does.StartWith("biur").And.Not.Contain("\uFFFD"));
    }

    [Test]
    public void SessionOfAnotherTypeIsReportedAndNotTurnedIntoSsh()
    {
        string name = "serial" + Guid.NewGuid().ToString("N");
        AddSession(name, "serial", null);

        Assert.That(Import(), Is.Empty);
        IMessage message = Runtime.MessageCollector.Messages.Single(m => m.Text.Contains(name));
        Assert.That(message.Class, Is.EqualTo(MessageClass.WarningMsg));
        Assert.That(message.OnlyLog, Is.False);
    }
}
