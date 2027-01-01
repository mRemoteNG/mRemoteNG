using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.VNC;
using mRemoteNG.PluginContracts;
using mRemoteNG.Plugins;
using mRemoteNG.Plugins.ARD;
using NSubstitute;
using NUnit.Framework;

namespace mRemoteNG.Plugins.ARD.Tests;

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
            new Version(1, 78, 2));

        IProtocolProviderPlugin plugin = plugins.OfType<IProtocolProviderPlugin>().Single();
        ProtocolBase protocol = plugin.CreateProtocol();

        Assert.That(plugin.Id, Is.EqualTo("mRp.ARD"));
        Assert.That(plugin.SupportedProtocol, Is.EqualTo(ProtocolType.ARD));
        Assert.That(protocol, Is.InstanceOf<ProtocolArd>());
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
