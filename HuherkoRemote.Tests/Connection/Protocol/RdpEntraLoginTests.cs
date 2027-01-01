using System;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Properties;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

[Apartment(ApartmentState.STA)]
public class RdpEntraLoginTests
{
    [TestCase("10.0.17763", false)] // Windows Server 2019
    [TestCase("10.0.19041", false)] // Windows 10 2004
    [TestCase("10.0.19042", true)]
    [TestCase("10.0.20348", true)] // Windows Server 2022
    [TestCase("10.0.22621", true)]
    public void OnlyRecentVersionsOfWindowsCanDoIt(string windows, bool expected) =>
        Assert.That(RdpProtocol.CanHaveEntraLogin(new Version(windows)), Is.EqualTo(expected));

    [TestCase(true, false, false, 0x904, true)]
    [TestCase(false, false, false, 0x904, false)]
    [TestCase(true, true, false, 0x904, false)]
    [TestCase(true, false, true, 0x904, false)]
    [TestCase(true, false, false, 0xB08, false)]
    public void OnlyTheFirstFailedLoginIsRepeated(bool isEntra, bool wasLoggedIn, bool wasRetried, int reason, bool expected) =>
        Assert.That(RdpProtocol.ShouldRetryEntraLogin(new ConnectionInfo { UseEntraSso = isEntra }, wasLoggedIn, wasRetried, reason), Is.EqualTo(expected));

    // The name of the property is only known to the control of Windows, so it has to be asked. Nothing connects.
    [Test]
    [NonParallelizable]
    public void TheRdpControlOfThisWindowsAcceptsTheLogin()
    {
        if (!RdpProtocol.CanHaveEntraLogin(Environment.OSVersion.Version)) Assert.Ignore("This Windows is too old.");

        using SettingsSnapshot settings = new();
        // The handler for it expects the tab of a connection.
        OptionsStartupExitPage.Default.DisableRefocus = true;
        using Form form = new();
        // Windows makes the control only in a window that is shown, and Initialize waits for it.
        form.Show();
        ConnectionInfo info = new() { Hostname = "server.example.invalid", Protocol = ProtocolType.RDP, UseEntraSso = true, Password = "synthetic-not-used" };
        RdpProtocol protocol = new();
        protocol.InterfaceControl = new InterfaceControl(form, protocol, info);
        try
        {
            Assert.That(protocol.Initialize(), Is.True);
        }
        finally
        {
            protocol.Close();
        }
    }
}
