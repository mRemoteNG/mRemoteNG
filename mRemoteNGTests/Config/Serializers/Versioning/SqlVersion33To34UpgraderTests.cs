using System;
using mRemoteNG.Config.DatabaseConnectors;
using mRemoteNG.Config.Serializers.Versioning;
using NSubstitute;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers.Versioning;

public class SqlVersion33To34UpgraderTests
{
    private SqlVersion33To34Upgrader _versionUpgrader;

    [SetUp]
    public void Setup()
    {
        var sqlConnector = Substitute.For<MSSqlDatabaseConnector>("", "", "", "");
        _versionUpgrader = new SqlVersion33To34Upgrader(sqlConnector);
    }

    [Test]
    public void CanUpgradeIfVersionIs33()
    {
        Assert.That(_versionUpgrader.CanUpgrade(new Version(3, 3)), Is.True);
    }

    [Test]
    public void CannotUpgradeIfVersionIs34()
    {
        Assert.That(_versionUpgrader.CanUpgrade(new Version(3, 4)), Is.False);
    }

    [Test]
    public void ExceptionThrownWhenConstructorGivenNullArg()
    {
        Assert.Throws<ArgumentNullException>(() => new SqlVersion33To34Upgrader(null));
    }
}