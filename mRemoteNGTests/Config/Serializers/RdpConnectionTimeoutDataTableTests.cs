using System.Data;
using System.Linq;
using System.Security;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Sql;
using mRemoteNG.Connection;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers;

/// <summary>The RDP connection timeout is stored in the SQL connections table.</summary>
public class RdpConnectionTimeoutDataTableTests
{
    private ICryptographyProvider _cryptographyProvider;

    [SetUp]
    public void Setup()
    {
        _cryptographyProvider = new LegacyRijndaelCryptographyProvider();
    }

    private DataTable Serialize(ConnectionInfo connection) =>
        new DataTableSerializer(new SaveFilter(), _cryptographyProvider, new SecureString()).Serialize(connection);

    private ConnectionInfo Deserialize(DataTable table) =>
        (ConnectionInfo)new DataTableDeserializer(_cryptographyProvider, new SecureString())
            .Deserialize(table).GetRecursiveChildList().First();

    [Test]
    public void TimeoutAndItsInheritanceAreWritten()
    {
        DataTable table = Serialize(new ConnectionInfo { RDPConnectionTimeout = 90, Inheritance = { RDPConnectionTimeout = true } });

        Assert.That(table.Rows[0]["RDPConnectionTimeout"], Is.EqualTo(90));
        Assert.That(table.Rows[0]["InheritRDPConnectionTimeout"], Is.EqualTo(true));
    }

    [Test]
    public void TimeoutAndItsInheritanceAreReadBack()
    {
        DataTable table = Serialize(new ConnectionInfo { RDPConnectionTimeout = 90, Inheritance = { RDPConnectionTimeout = true } });

        ConnectionInfo loaded = Deserialize(table);

        Assert.That(loaded.Inheritance.RDPConnectionTimeout, Is.True);
        // Without a parent to inherit from, a connection keeps its own stored value
        Assert.That(loaded.RDPConnectionTimeout, Is.EqualTo(90));
    }

    [Test]
    public void OwnTimeoutIsReadBack()
    {
        ConnectionInfo loaded = Deserialize(Serialize(new ConnectionInfo { RDPConnectionTimeout = 240 }));

        Assert.That(loaded.RDPConnectionTimeout, Is.EqualTo(240));
    }

    [Test]
    public void TableWithoutTheColumnsLoadsWithTheGlobalTimeout()
    {
        // A table that has not been upgraded to schema 3.4 yet
        DataTable table = Serialize(new ConnectionInfo { RDPConnectionTimeout = 90 });
        table.Columns.Remove("RDPConnectionTimeout");
        table.Columns.Remove("InheritRDPConnectionTimeout");

        ConnectionInfo loaded = Deserialize(table);

        Assert.That(loaded.RDPConnectionTimeout, Is.Zero);
        Assert.That(loaded.Inheritance.RDPConnectionTimeout, Is.False);
    }
}