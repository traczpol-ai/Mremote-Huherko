using System;
using System.IO;
using System.Linq;
using System.Xml;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Container;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.MiscSerializers;

/// <summary>The documents are made up after the element names of an export. No real one was available.</summary>
public class RemoteDesktopManagerDeserializerTests
{
    private const string EncryptedPassword = "c3ludGhldGljLW5vdC1hLXBhc3N3b3Jk";

    internal const string Document = $"""
        <?xml version="1.0"?>
        <ArrayOfConnection>
          <Connection>
            <ConnectionType>Group</ConnectionType>
            <Group>Servers\Windows</Group>
            <Name>Windows</Name>
            <Description>the Windows servers</Description>
          </Connection>
          <Connection>
            <AuthentificationLevel>DontConnect</AuthentificationLevel>
            <ConnectionType>RDPConfigured</ConnectionType>
            <Console>true</Console>
            <Description>a server</Description>
            <DisableWallpaper>true</DisableWallpaper>
            <Group>Servers\Windows</Group>
            <Name>rdp</Name>
            <ScreenColor>C16Bits</ScreenColor>
            <ScreenSize>FullScreen</ScreenSize>
            <SoundHook>DoNotPlay</SoundHook>
            <Url>rdp.example:3390</Url>
            <UsesClipboard>false</UsesClipboard>
            <UsesHardDrives>false</UsesHardDrives>
            <MetaInformation>
              <MAC>02:00:00:00:00:01</MAC>
              <PasswordHistory><PasswordHistory><SafePassword>{EncryptedPassword}</SafePassword></PasswordHistory></PasswordHistory>
            </MetaInformation>
            <RDP>
              <Domain>EXAMPLE</Domain>
              <GatewayHostname>gateway.example</GatewayHostname>
              <GatewaySafePassword>{EncryptedPassword}</GatewaySafePassword>
              <GatewayUsageMethod>ModeDirect</GatewayUsageMethod>
              <GatewayUserName>gateway-user</GatewayUserName>
              <SafePassword>{EncryptedPassword}</SafePassword>
              <UserName>rdp-user</UserName>
            </RDP>
          </Connection>
          <Connection>
            <ConnectionType>SSHShell</ConnectionType>
            <Group>Servers</Group>
            <Name>ssh</Name>
            <Terminal>
              <Host>192.0.2.7</Host>
              <HostPort>2222</HostPort>
              <PrivateKeyPromptForPassPhrase>false</PrivateKeyPromptForPassPhrase>
              <Username>ssh-user</Username>
            </Terminal>
          </Connection>
          <Connection>
            <ConnectionType>Telnet</ConnectionType>
            <Name>telnet</Name>
            <Terminal><Host>2001:db8::7</Host></Terminal>
          </Connection>
          <Connection>
            <ConnectionType>VNC</ConnectionType>
            <Name>vnc</Name>
            <VNC>
              <Host>vnc.example</Host>
              <MsDomain>EXAMPLE</MsDomain>
              <MsUser>vnc-user</MsUser>
              <MsSafePassword>{EncryptedPassword}</MsSafePassword>
              <Port>5901</Port>
            </VNC>
          </Connection>
          <Connection>
            <ConnectionType>WebBrowser</ConnectionType>
            <Name>web</Name>
            <WebBrowserUrl>http://web.example:8080/start</WebBrowserUrl>
            <Web><UserName>web-user</UserName></Web>
          </Connection>
          <Connection>
            <ConnectionType>Credential</ConnectionType>
            <Name>shared login</Name>
            <Credentials><UserName>secret-user</UserName><SafePassword>{EncryptedPassword}</SafePassword></Credentials>
          </Connection>
          <Connection>
            <ConnectionType>RDPConfigured</ConnectionType>
            <Name>variable</Name>
            <Url>$HOST$</Url>
          </Connection>
        </ArrayOfConnection>
        """;

    [Test]
    public void EveryEntryIsImportedOrReported()
    {
        RemoteDesktopManagerDeserializer deserializer = new();
        ContainerInfo root = Read(Document, deserializer);

        Assert.That(root.Children.Select(node => node.Name), Is.EqualTo(new[] { "Servers", "telnet", "vnc", "web" }));
        ContainerInfo servers = (ContainerInfo)root.Children[0];
        Assert.That(servers.Children.Select(node => node.Name), Is.EqualTo(new[] { "Windows", "ssh" }));
        Assert.That(servers.Children[0].Description, Is.EqualTo("the Windows servers"));
        Assert.That(((ContainerInfo)servers.Children[0]).Children.Single().Name, Is.EqualTo("rdp"));

        Assert.That(deserializer.PasswordsNotImported, Is.EqualTo(2));
        Assert.That(deserializer.SkippedEntries, Is.EqualTo(new[]
        {
            "#7 shared login: " + string.Format(Language.RdmImportUnsupportedType, "Credential"),
            "#8 variable: " + string.Format(Language.RdmImportInvalidHost, "$HOST$")
        }));
        Assert.That(root.GetRecursiveChildList().Select(node => node.Password ?? ""), Is.All.Empty);
    }

    [Test]
    public void AddressesAndLoginsAreRead()
    {
        ContainerInfo root = Read(Document, new RemoteDesktopManagerDeserializer());

        Assert.That(root.GetRecursiveChildList().Where(node => node is not ContainerInfo).ToDictionary(node => node.Name, node => (node.Protocol, node.Hostname, node.Port, node.Username)),
            Is.EquivalentTo(new System.Collections.Generic.Dictionary<string, (ProtocolType, string, int, string)>
            {
                ["rdp"] = (ProtocolType.RDP, "rdp.example", 3390, "rdp-user"),
                ["ssh"] = (ProtocolType.SSH2, "192.0.2.7", 2222, "ssh-user"),
                ["telnet"] = (ProtocolType.Telnet, "2001:db8::7", 23, ""),
                ["vnc"] = (ProtocolType.VNC, "vnc.example", 5901, "vnc-user"),
                ["web"] = (ProtocolType.HTTP, "http://web.example:8080/start", 80, "web-user")
            }));
        ConnectionInfo vnc = root.GetRecursiveChildList().Single(node => node.Name == "vnc");
        Assert.That((vnc.VNCAuthMode, vnc.Domain), Is.EqualTo((ProtocolVNC.AuthMode.AuthWin, "EXAMPLE")));
    }

    [Test]
    public void RdpOptionsAreReadAndTheOthersKeepTheirDefault()
    {
        ConnectionInfo rdp = Read(Document, new RemoteDesktopManagerDeserializer()).GetRecursiveChildList().Single(node => node.Name == "rdp");

        Assert.Multiple(() =>
        {
            Assert.That(rdp.RDPAuthenticationLevel, Is.EqualTo(AuthenticationLevel.AuthRequired));
            Assert.That(rdp.UseConsoleSession, Is.True);
            Assert.That(rdp.DisplayWallpaper, Is.False);
            Assert.That(rdp.Colors, Is.EqualTo(RDPColors.Colors16Bit));
            Assert.That(rdp.Resolution, Is.EqualTo(RDPResolutions.Fullscreen));
            Assert.That(rdp.RedirectSound, Is.EqualTo(RDPSounds.DoNotPlay));
            Assert.That(rdp.RedirectClipboard, Is.False);
            Assert.That(rdp.RedirectDiskDrives, Is.EqualTo(RDPDiskDrives.None));
            Assert.That(rdp.MacAddress, Is.EqualTo("02:00:00:00:00:01"));
            Assert.That((rdp.RDGatewayUsageMethod, rdp.RDGatewayHostname, rdp.RDGatewayUsername, rdp.RDGatewayPassword),
                        Is.EqualTo((RDGatewayUsageMethod.Always, "gateway.example", "gateway-user", "")));
            Assert.That(rdp.RedirectPrinters, Is.EqualTo(new ConnectionInfo().RedirectPrinters));
        });

        // Remote Desktop Manager leaves the element out if it does not verify the server.
        ConnectionInfo other = Read(Entry("RDPConfigured", "<Url>a.example</Url>"), new RemoteDesktopManagerDeserializer()).Children.Single();
        Assert.That(other.RDPAuthenticationLevel, Is.EqualTo(new ConnectionInfo().RDPAuthenticationLevel));
    }

    [Test]
    public void AnEntryInsideOfAnExportElementIsFound()
    {
        string entry = Entry("RDPConfigured", "<Url>a.example</Url>").Replace("ArrayOfConnection", "Connections");
        Assert.That(Read($"<RDMExport><Version>1</Version>{entry}</RDMExport>", new RemoteDesktopManagerDeserializer()).Children.Single().Hostname, Is.EqualTo("a.example"));
    }

    [TestCase("a.example:port")]
    [TestCase("a.example:")]
    [TestCase("a example")]
    [TestCase("")]
    public void AnEntryWithoutAnAddressIsReported(string address)
    {
        RemoteDesktopManagerDeserializer deserializer = new();
        Assert.That(Read(Entry("RDPConfigured", $"<Url>{address}</Url>"), deserializer).Children, Is.Empty);
        Assert.That(deserializer.SkippedEntries, Has.Count.EqualTo(1));
    }

    [Test]
    public void FoldersThatAreNestedTooDeeplyAreReported()
    {
        RemoteDesktopManagerDeserializer deserializer = new();
        string path = string.Join('\\', Enumerable.Repeat("a", RdmFolders.MaxDepth + 1));

        Assert.That(Read(Entry("RDPConfigured", $"<Url>a.example</Url><Group>{path}</Group>"), deserializer).Children, Is.Empty);
        Assert.That(deserializer.SkippedEntries.Single(), Does.Contain(string.Format(Language.RdmImportTooDeep, RdmFolders.MaxDepth)));
    }

    [TestCase("<other />")]
    [TestCase("<ArrayOfConnection />")]
    [TestCase("<RDMExport><Data>AAAA</Data></RDMExport>")]
    public void AFileWithoutEntriesIsRefused(string xml) =>
        Assert.That(() => Read(xml, new RemoteDesktopManagerDeserializer()), Throws.TypeOf<FileFormatException>());

    private static string Entry(string type, string content) =>
        $"<ArrayOfConnection><Connection><ConnectionType>{type}</ConnectionType><Name>entry</Name>{content}</Connection></ArrayOfConnection>";

    private static ContainerInfo Read(string xml, RemoteDesktopManagerDeserializer deserializer) => deserializer.Deserialize(SecureXmlHelper.LoadXmlFromString(xml));
}
