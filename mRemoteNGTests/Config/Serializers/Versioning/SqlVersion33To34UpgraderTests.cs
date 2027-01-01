using System;
using System.Data.Common;
using System.Security;
using mRemoteNG.Config.DatabaseConnectors;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Sql;
using mRemoteNG.Config.Serializers.Versioning;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using mRemoteNGTests.TestHelpers;
using NSubstitute;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers.Versioning;

public class SqlVersion33To34UpgraderTests
{
    private static readonly SecureString RootPassword = "the root password".ConvertToSecureString();

    private SqlVersion33To34Upgrader _versionUpgrader;
    private LegacyRijndaelCryptographyProvider _oldProvider;
    private DerivedKeyCryptographyProvider _newProvider;

    [SetUp]
    public void Setup()
    {
        var sqlConnector = Substitute.For<MSSqlDatabaseConnector>("", "", "", "");
        _versionUpgrader = new SqlVersion33To34Upgrader(sqlConnector, RootPassword);
        _oldProvider = new LegacyRijndaelCryptographyProvider();
        _newProvider = new DerivedKeyCryptographyProvider(DerivedKeyCryptographyProvider.NewSalt(), 1000);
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
    public void TheUpgradeNeedsThePassword()
    {
        var sqlConnector = Substitute.For<MSSqlDatabaseConnector>("", "", "", "");

        Assert.Throws<ArgumentNullException>(() => new SqlVersion33To34Upgrader(sqlConnector, null));
    }

    [Test]
    public void StoredPasswordIsReadableUnderTheNewKey()
    {
        string stored = _oldProvider.Encrypt("the connection password", RootPassword);

        string moved = SqlVersion33To34Upgrader.Reencrypt(stored, _oldProvider, _newProvider, RootPassword);

        Assert.That(_newProvider.Decrypt(moved, RootPassword), Is.EqualTo("the connection password"));
    }

    // The loader has always taken a value the key does not open as an unencrypted one.
    [Test]
    public void UnencryptedValueIsKeptAsItIs()
    {
        string moved = SqlVersion33To34Upgrader.Reencrypt("typed in by hand", _oldProvider, _newProvider, RootPassword);

        Assert.That(_newProvider.Decrypt(moved, RootPassword), Is.EqualTo("typed in by hand"));
    }

    [TestCase(null)]
    [TestCase("")]
    public void EmptyValueStaysEmpty(string stored)
    {
        Assert.That(SqlVersion33To34Upgrader.Reencrypt(stored, _oldProvider, _newProvider, RootPassword), Is.EqualTo(stored));
    }

    [TestCase("ThisIsProtected")]
    [TestCase("ThisIsNotProtected")]
    public void RootMarkerStillAuthenticatesThePassword(string marker)
    {
        string stored = _oldProvider.Encrypt(marker, RootPassword);

        string moved = SqlVersion33To34Upgrader.Reencrypt(stored, _oldProvider, _newProvider, RootPassword);

        Assert.That(_newProvider.Decrypt(moved, RootPassword), Is.EqualTo(marker));
    }

    [TestCase(SqlDatabaseMetaDataRetriever.ProtectedMarker)]
    [TestCase(SqlDatabaseMetaDataRetriever.NotProtectedMarker)]
    public void RightPasswordOpensTheRoot(string marker)
    {
        string protectedValue = _oldProvider.Encrypt(marker, RootPassword);

        Assert.DoesNotThrow(() => SqlVersion33To34Upgrader.EnsurePasswordOpensRoot(protectedValue, _oldProvider, RootPassword));
    }

    // The old key has no integrity check, and moving the passwords under a wrong password that
    // happens to decrypt the root would lose them for good.
    [Test]
    public void WrongPasswordThatDecryptsTheRootIsRefused()
    {
        string protectedValue = _oldProvider.Encrypt(SqlDatabaseMetaDataRetriever.ProtectedMarker, RootPassword);
        SecureString wrongPassword = LegacyPasswordHelpers.WrongPasswordThatDecrypts(protectedValue);

        Assert.Throws<EncryptionException>(() => SqlVersion33To34Upgrader.EnsurePasswordOpensRoot(protectedValue, _oldProvider, wrongPassword));
    }

    [Test]
    public void WrongPasswordThatDoesNotDecryptTheRootIsRefused()
    {
        string protectedValue = _oldProvider.Encrypt(SqlDatabaseMetaDataRetriever.ProtectedMarker, RootPassword);

        Assert.Throws<EncryptionException>(() => SqlVersion33To34Upgrader.EnsurePasswordOpensRoot(protectedValue, _oldProvider, "not the root password".ConvertToSecureString()));
    }

    [TestCase("")]
    [TestCase("ThisIsProtected, but not quite")]
    public void RootWithoutAMarkerIsRefused(string plainText)
    {
        string protectedValue = plainText == "" ? "" : _oldProvider.Encrypt(plainText, RootPassword);

        Assert.Throws<EncryptionException>(() => SqlVersion33To34Upgrader.EnsurePasswordOpensRoot(protectedValue, _oldProvider, RootPassword));
    }

    [Test]
    public void ColumnThatIsThereIsNotAdded()
    {
        bool added = false;

        SqlVersion33To34Upgrader.AddColumnIfMissing(() => true, () => added = true);

        Assert.That(added, Is.False);
    }

    [Test]
    public void MissingColumnIsAdded()
    {
        bool added = false;

        SqlVersion33To34Upgrader.AddColumnIfMissing(() => added, () => added = true);

        Assert.That(added, Is.True);
    }

    // Two clients can both find the column missing; the ALTER of the second then fails.
    [Test]
    public void ColumnAddedByAnotherClientMeanwhileIsTakenAsAdded()
    {
        bool addedByTheOtherClient = false;

        Assert.DoesNotThrow(() => SqlVersion33To34Upgrader.AddColumnIfMissing(
            () => addedByTheOtherClient,
            () =>
            {
                addedByTheOtherClient = true;
                throw new TestDbException();
            }));
    }

    [Test]
    public void FailureToAddAColumnThatIsStillMissingIsReported()
    {
        Assert.Throws<TestDbException>(() => SqlVersion33To34Upgrader.AddColumnIfMissing(() => false, () => throw new TestDbException()));
    }

    // 751 bytes is the longest password the old form fits in the 1,024 characters of the old
    // column, and the new form of it does not fit there.
    [Test]
    public void LongestPasswordOfTheOldColumnFitsTheNewOne()
    {
        string stored = _oldProvider.Encrypt(new string('p', 751), RootPassword);
        Assume.That(stored.Length, Is.LessThanOrEqualTo(1024));

        string moved = SqlVersion33To34Upgrader.Reencrypt(stored, _oldProvider, _newProvider, RootPassword);

        Assert.That(moved.Length, Is.GreaterThan(1024).And.LessThanOrEqualTo(SqlVersion33To34Upgrader.PasswordColumnLength));
    }

    // A value the old key does not open is kept as it is: 1,024 characters of 3 bytes each in UTF-8.
    [Test]
    public void LongestUnencryptedValueOfTheOldColumnFitsTheNewOne()
    {
        string moved = SqlVersion33To34Upgrader.Reencrypt(new string('\u20ac', 1024), _oldProvider, _newProvider, RootPassword);

        Assert.That(moved.Length, Is.LessThanOrEqualTo(SqlVersion33To34Upgrader.PasswordColumnLength));
    }

    [Test]
    public void PasswordColumnsAreWidenedOnSqlServer()
    {
        Assert.That(SqlVersion33To34Upgrader.WidenPasswordColumnStatements(true), Is.EqualTo(new[]
        {
            "ALTER TABLE tblCons ALTER COLUMN [Password] varchar(8000) NULL",
            "ALTER TABLE tblCons ALTER COLUMN [RDGatewayPassword] varchar(8000) NULL",
            "ALTER TABLE tblCons ALTER COLUMN [VNCProxyPassword] varchar(8000) NULL",
        }));
    }

    [Test]
    public void PasswordColumnsBecomeTextOnMySql()
    {
        Assert.That(SqlVersion33To34Upgrader.WidenPasswordColumnStatements(false), Is.EqualTo(new[]
        {
            "ALTER TABLE tblCons MODIFY COLUMN `Password` text DEFAULT NULL",
            "ALTER TABLE tblCons MODIFY COLUMN `RDGatewayPassword` text DEFAULT NULL",
            "ALTER TABLE tblCons MODIFY COLUMN `VNCProxyPassword` text DEFAULT NULL",
        }));
    }

    private sealed class TestDbException : DbException
    {
    }
}
