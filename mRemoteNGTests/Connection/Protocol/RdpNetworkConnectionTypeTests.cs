using System;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Properties;
using mRemoteNG.Tools;
using NUnit.Framework;

namespace mRemoteNGTests.Connection.Protocol;

public class RdpNetworkConnectionTypeTests
{
    [Test]
    public void NewConnectionsKeepTheModemTypeByDefault()
    {
        // Modem makes the server honor the connection's performance flags (#323)
        Assert.That(Settings.Default.Properties["ConDefaultNetworkConnectionType"].DefaultValue,
            Is.EqualTo(nameof(RdpNetworkConnectionType.Modem)));
        Assert.That(Settings.Default.Properties["InhDefaultNetworkConnectionType"].DefaultValue, Is.EqualTo("False"));
    }

    [TestCase(RdpNetworkConnectionType.Modem)]
    [TestCase(RdpNetworkConnectionType.Lan)]
    [TestCase(RdpNetworkConnectionType.AutoDetect)]
    public void TheConnectionsTypeIsSentToTheClient(RdpNetworkConnectionType type)
    {
        ConnectionInfo info = new() { NetworkConnectionType = type };

        Assert.That(RdpProtocol7.GetNetworkConnectionType(info), Is.EqualTo(type));
    }

    [TestCase(0)]
    [TestCase(8)]
    public void AnInvalidTypeIsSentAsModem(int value)
    {
        ConnectionInfo info = new() { NetworkConnectionType = (RdpNetworkConnectionType)value };

        Assert.That(RdpProtocol7.GetNetworkConnectionType(info), Is.EqualTo(RdpNetworkConnectionType.Modem));
    }

    [Test]
    public void EveryTypeHasADisplayText()
    {
        MiscTools.EnumTypeConverter converter = new(typeof(RdpNetworkConnectionType));

        foreach (RdpNetworkConnectionType type in Enum.GetValues<RdpNetworkConnectionType>())
        {
            string text = (string)converter.ConvertTo(null, null, type, typeof(string));
            Assert.That(text, Is.Not.Empty.And.Not.EqualTo(type.ToString()), type.ToString());
        }
    }
}
