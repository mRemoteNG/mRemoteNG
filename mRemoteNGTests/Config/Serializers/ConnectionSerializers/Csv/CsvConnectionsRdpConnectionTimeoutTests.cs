using System.Linq;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Csv;
using mRemoteNG.Connection;
using mRemoteNG.Credential;
using mRemoteNG.Security;
using NSubstitute;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers.ConnectionSerializers.Csv;

/// <summary>The RDP connection timeout survives an export to CSV and an import.</summary>
public class CsvConnectionsRdpConnectionTimeoutTests
{
    private CsvConnectionsDeserializerMremotengFormat _deserializer;
    private CsvConnectionsSerializerMremotengFormat _serializer;

    [SetUp]
    public void Setup()
    {
        _deserializer = new CsvConnectionsDeserializerMremotengFormat();
        _serializer = new CsvConnectionsSerializerMremotengFormat(new SaveFilter(), Substitute.For<ICredentialRepositoryList>());
    }

    private ConnectionInfo RoundTrip(ConnectionInfo connection)
    {
        string csv = _serializer.Serialize(connection);
        return _deserializer.Deserialize(csv).GetRecursiveChildList().First();
    }

    [Test]
    public void TimeoutSurvivesAnExportAndAnImport()
    {
        ConnectionInfo loaded = RoundTrip(new ConnectionInfo { Name = "con", Hostname = "server", RDPConnectionTimeout = 90 });

        Assert.That(loaded.RDPConnectionTimeout, Is.EqualTo(90));
    }

    [Test]
    public void InheritanceOfTheTimeoutSurvivesAnExportAndAnImport()
    {
        ConnectionInfo loaded = RoundTrip(new ConnectionInfo { Name = "con", Inheritance = { RDPConnectionTimeout = true } });

        Assert.That(loaded.Inheritance.RDPConnectionTimeout, Is.True);
    }

    [Test]
    public void NoTimeoutStaysTheGlobalTimeout()
    {
        ConnectionInfo loaded = RoundTrip(new ConnectionInfo { Name = "con" });

        Assert.That(loaded.RDPConnectionTimeout, Is.Zero);
        Assert.That(loaded.Inheritance.RDPConnectionTimeout, Is.False);
    }

    [Test]
    public void ColumnsAreAddedAfterTheExistingOnes()
    {
        // The importer finds columns by name, but a spreadsheet reader sees them by position, so the new
        // columns come last and the position of every existing column is unchanged.
        string header = _serializer.Serialize(new ConnectionInfo { Name = "con" }).Split('\n')[0].TrimEnd('\r');

        string[] columns = header.Split(';');
        Assert.That(columns, Does.Contain("RDPConnectionTimeout"));
        Assert.That(columns.Last(), Is.EqualTo("InheritRDPConnectionTimeout"));
        Assert.That(columns.ToList().IndexOf("RDPConnectionTimeout"), Is.GreaterThan(columns.ToList().IndexOf("PluginData")));
    }
}