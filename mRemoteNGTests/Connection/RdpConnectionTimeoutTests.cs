using System.Threading;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Container;
using mRemoteNG.Properties;
using NUnit.Framework;

namespace mRemoteNGTests.Connection;

/// <summary>
/// A connection can have its own RDP connection timeout, for a server that is slow to log in. It falls
/// back to the global timeout from Options &gt; Connections when it has none.
/// </summary>
[Apartment(ApartmentState.STA)]
public class RdpConnectionTimeoutTests
{
    private int _originalGlobalTimeout;

    [SetUp]
    public void Setup()
    {
        _originalGlobalTimeout = Settings.Default.ConRDPOverallConnectionTimeout;
        Settings.Default.ConRDPOverallConnectionTimeout = 20;
    }

    [TearDown]
    public void Teardown()
    {
        Settings.Default.ConRDPOverallConnectionTimeout = _originalGlobalTimeout;
    }

    [Test]
    public void NewConnectionsUseTheGlobalTimeout()
    {
        Assert.That(new ConnectionInfo().RDPConnectionTimeout, Is.Zero);
    }

    [Test]
    public void ConnectionWithoutItsOwnTimeoutGetsTheGlobalOne()
    {
        Settings.Default.ConRDPOverallConnectionTimeout = 45;

        Assert.That(RdpProtocol.GetConnectionTimeout(new ConnectionInfo()), Is.EqualTo(45));
    }

    [Test]
    public void ConnectionWithItsOwnTimeoutKeepsIt()
    {
        Assert.That(RdpProtocol.GetConnectionTimeout(new ConnectionInfo { RDPConnectionTimeout = 90 }), Is.EqualTo(90));
    }

    [Test]
    public void ItsOwnTimeoutCanBeShorterThanTheGlobalOne()
    {
        Settings.Default.ConRDPOverallConnectionTimeout = 120;

        Assert.That(RdpProtocol.GetConnectionTimeout(new ConnectionInfo { RDPConnectionTimeout = 30 }), Is.EqualTo(30));
    }

    [Test]
    public void NoConnectionGetsTheGlobalTimeout()
    {
        Settings.Default.ConRDPOverallConnectionTimeout = 60;

        Assert.That(RdpProtocol.GetConnectionTimeout(null), Is.EqualTo(60));
    }

    [TestCase(-5, 0)]
    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(90, 90)]
    [TestCase(600, 600)]
    [TestCase(601, 600)]
    [TestCase(100000, 600)]
    public void TimeoutIsKeptWithinWhatTheRdpControlAccepts(int value, int expected)
    {
        ConnectionInfo connection = new() { RDPConnectionTimeout = value };

        Assert.That(connection.RDPConnectionTimeout, Is.EqualTo(expected));
    }

    [Test]
    public void ConnectionInheritsTheTimeoutOfItsFolder()
    {
        ContainerInfo folder = new() { RDPConnectionTimeout = 75 };
        ConnectionInfo connection = new() { Inheritance = { RDPConnectionTimeout = true } };
        folder.AddChild(connection);

        Assert.That(connection.RDPConnectionTimeout, Is.EqualTo(75));
        Assert.That(RdpProtocol.GetConnectionTimeout(connection), Is.EqualTo(75));
    }

    [Test]
    public void ChangingTheTimeoutNotifiesListeners()
    {
        ConnectionInfo connection = new();
        bool notified = false;
        connection.PropertyChanged += (_, args) => notified |= args.PropertyName == nameof(ConnectionInfo.RDPConnectionTimeout);

        connection.RDPConnectionTimeout = 90;

        Assert.That(notified, Is.True);
    }
}