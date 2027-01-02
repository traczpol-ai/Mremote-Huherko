using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HuherkoRemote.App.Info;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins;
using HuherkoRemote.Plugins.ARD;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.ARD.Tests;

[TestFixture]
public sealed class ArdProtocolPluginTests
{
    [Test]
    [Apartment(ApartmentState.STA)]
    public void PluginDiscoveryProvidesArdProtocol()
    {
        PluginService service = new();
        IEnumerable<IPlugin> plugins = service.DiscoverPlugins(
            typeof(ArdProtocolPlugin).Assembly,
            Substitute.For<IPluginContext>(),
            GeneralAppInfo.GetApplicationVersion());

        IProtocolProviderPlugin plugin = plugins.OfType<IProtocolProviderPlugin>().Single();
        ProtocolBase protocol = plugin.CreateProtocol();

        Assert.That(plugin.Id, Is.EqualTo("mRp.ARD"));
        Assert.That(plugin.SupportedProtocol, Is.EqualTo(ProtocolType.ARD));
        Assert.That(protocol, Is.InstanceOf<ProtocolVNC>());
    }

    [Test]
    public void ArdProtocolRequiresItsPlugin()
    {
        ProtocolFactory factory = new(new PluginService());

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => factory.CreateProtocol(new ConnectionInfo { Protocol = ProtocolType.ARD }));

        Assert.That(exception.Message, Is.EqualTo("The ARD protocol plugin is not installed or enabled."));
    }
}
