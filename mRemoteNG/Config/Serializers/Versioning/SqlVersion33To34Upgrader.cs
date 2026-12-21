using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using mRemoteNG.App;
using mRemoteNG.Config.DatabaseConnectors;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Sql;
using mRemoteNG.Messages;
using mRemoteNG.Resources.Language;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;

namespace mRemoteNG.Config.Serializers.Versioning
{
    /// <summary>
    /// Moves the passwords stored in the database from a key that was the MD5 of the password to
    /// one derived once for the database with PBKDF2-HMAC-SHA256 (CVE-2026-87868). It needs the
    /// password the connection list was opened with, and moves everything in one transaction, so
    /// if anything fails the database stays at version 3.3. Clients older than 3.4 cannot read
    /// the passwords afterwards.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class SqlVersion33To34Upgrader : IVersionUpgrader
    {
        private static readonly string[] PasswordColumns = ["Password", "RDGatewayPassword", "VNCProxyPassword"];

        /// <summary>
        /// The width of the password columns on SQL Server from version 3.4 on. A value takes
        /// more room in the new form than in the old one: a password of 751 bytes, the longest
        /// the old form fits in 1,024 characters, takes 1,040, and a value the old key does not
        /// open is kept as it is, so 1,024 characters of up to 3 bytes each in UTF-8 take 4,136.
        /// On MySQL the columns become text, which also keeps them out of the row size limit.
        /// </summary>
        internal const int PasswordColumnLength = 8000;

        private readonly Version _version = new(3, 4);
        private readonly IDatabaseConnector _databaseConnector;
        private readonly SecureString _password;

        public SqlVersion33To34Upgrader(IDatabaseConnector databaseConnector, SecureString password)
        {
            _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));
            _password = password ?? throw new ArgumentNullException(nameof(password));
        }

        public bool CanUpgrade(Version currentVersion)
        {
            return currentVersion < _version;
        }

        public Version Upgrade()
        {
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"Upgrading database to version {_version}.");

            // Outside the transaction: MySQL commits on ALTER TABLE anyway. Each step can run
            // again, so a migration that failed after it can be started over.
            AddColumnIfMissing("KdfSalt", "varchar(64)");
            AddColumnIfMissing("KdfIterations", "int");
            foreach (string statement in WidenPasswordColumnStatements(IsMsSql))
                Execute(statement);

            LegacyRijndaelCryptographyProvider oldProvider = new();
            DerivedKeyCryptographyProvider newProvider = DerivedKeyCryptographyProvider.WithNewSalt();

            using DbTransaction transaction = _databaseConnector.DbConnection().BeginTransaction(IsolationLevel.Serializable);
            using (DbCommand versionCommand = Command(
                IsMsSql
                    ? "SELECT ConfVersion FROM tblRoot WITH (UPDLOCK, HOLDLOCK)"
                    : "SELECT ConfVersion FROM tblRoot FOR UPDATE",
                transaction))
            {
                Version currentVersion = new((string)versionCommand.ExecuteScalar());
                if (currentVersion >= _version)
                {
                    transaction.Commit();
                    return currentVersion;
                }
            }

            string protectedValue = ReadProtected(transaction);
            EnsurePasswordOpensRoot(protectedValue, oldProvider, _password);
            ReencryptConnections(transaction, oldProvider, newProvider);
            UpdateRoot(transaction, protectedValue, oldProvider, newProvider);
            transaction.Commit();

            return _version;
        }

        /// <summary>
        /// A stored value in the new form. A value the old key does not open is taken as it is,
        /// the way the loader has always read such a value.
        /// </summary>
        internal static string Reencrypt(string stored, ICryptographyProvider oldProvider, ICryptographyProvider newProvider, SecureString password)
        {
            if (string.IsNullOrEmpty(stored)) return stored;

            string plainText;
            try
            {
                plainText = oldProvider.Decrypt(stored, password);
            }
            catch (EncryptionException)
            {
                plainText = stored;
            }

            return newProvider.Encrypt(plainText, password);
        }

        /// <summary>
        /// Refuses a password the root marker does not confirm. The old key has no integrity
        /// check: about one wrong password in 256 decrypts without an error, and moving the
        /// passwords under it would lose them. It is checked against the root as it is inside
        /// the transaction, when nobody else can change it.
        /// </summary>
        internal static void EnsurePasswordOpensRoot(string protectedValue, ICryptographyProvider oldProvider, SecureString password)
        {
            string marker;
            try
            {
                marker = oldProvider.Decrypt(protectedValue, password);
            }
            catch (EncryptionException ex)
            {
                throw new EncryptionException(Language.ErrorDatabaseNotUpgradedWrongPassword, ex);
            }

            if (!SqlDatabaseMetaDataRetriever.IsRootMarker(marker))
                throw new EncryptionException(Language.ErrorDatabaseNotUpgradedWrongPassword);
        }

        internal static IEnumerable<string> WidenPasswordColumnStatements(bool isMsSql) =>
            PasswordColumns.Select(column => isMsSql
                ? $"ALTER TABLE tblCons ALTER COLUMN [{column}] varchar({PasswordColumnLength}) NULL"
                : $"ALTER TABLE tblCons MODIFY COLUMN `{column}` text DEFAULT NULL");

        private bool IsMsSql => _databaseConnector is MSSqlDatabaseConnector;

        /// <summary>
        /// Adds a column when it is missing. Two clients that open the database at the same time
        /// can both find it missing; the ALTER of the second then fails, and the column is there.
        /// </summary>
        internal static void AddColumnIfMissing(Func<bool> columnExists, Action addColumn)
        {
            if (columnExists())
                return;

            try
            {
                addColumn();
            }
            catch (DbException) when (columnExists())
            {
                // Another client added it between the probe and the ALTER.
            }
        }

        private void AddColumnIfMissing(string column, string type)
        {
            string alter = IsMsSql
                ? $"ALTER TABLE tblRoot ADD {column} {type} NULL"
                : $"ALTER TABLE tblRoot ADD COLUMN `{column}` {type} DEFAULT NULL";
            AddColumnIfMissing(() => ColumnExists(column), () => Execute(alter));
        }

        private bool ColumnExists(string column)
        {
            try
            {
                using DbCommand probe = _databaseConnector.DbCommand($"SELECT {column} FROM tblRoot WHERE 1 = 0");
                probe.ExecuteNonQuery();
                return true;
            }
            catch (DbException)
            {
                return false;
            }
        }

        private void Execute(string sql)
        {
            using DbCommand command = _databaseConnector.DbCommand(sql);
            command.ExecuteNonQuery();
        }

        private void ReencryptConnections(DbTransaction transaction, ICryptographyProvider oldProvider, ICryptographyProvider newProvider)
        {
            List<(string Id, string[] Values)> rows = [];
            using (DbCommand select = Command($"SELECT ConstantID, {string.Join(", ", PasswordColumns)} FROM tblCons", transaction))
            using (DbDataReader reader = select.ExecuteReader())
            {
                while (reader.Read())
                {
                    string[] values = new string[PasswordColumns.Length];
                    for (int i = 0; i < values.Length; i++)
                        values[i] = reader.IsDBNull(i + 1) ? null : reader.GetString(i + 1);
                    rows.Add((reader.GetString(0), values));
                }
            }

            foreach ((string id, string[] values) in rows)
            {
                if (Array.TrueForAll(values, string.IsNullOrEmpty)) continue;

                using DbCommand update = Command(
                    "UPDATE tblCons SET Password = @Password, RDGatewayPassword = @RDGatewayPassword, VNCProxyPassword = @VNCProxyPassword WHERE ConstantID = @ConstantID",
                    transaction);
                for (int i = 0; i < PasswordColumns.Length; i++)
                    AddParameter(update, "@" + PasswordColumns[i], (object)Reencrypt(values[i], oldProvider, newProvider, _password) ?? DBNull.Value);
                AddParameter(update, "@ConstantID", id);
                update.ExecuteNonQuery();
            }
        }

        private string ReadProtected(DbTransaction transaction)
        {
            using DbCommand select = Command("SELECT Protected FROM tblRoot", transaction);
            return select.ExecuteScalar() as string ?? "";
        }

        private void UpdateRoot(DbTransaction transaction, string protectedValue, ICryptographyProvider oldProvider, DerivedKeyCryptographyProvider newProvider)
        {
            const string update = "UPDATE tblRoot SET Protected = @Protected, KdfSalt = @KdfSalt, KdfIterations = @KdfIterations, ConfVersion = @ConfVersion;";
            using DbCommand command = Command(IsMsSql ? update : $"SET SQL_SAFE_UPDATES=0; {update} SET SQL_SAFE_UPDATES=1;", transaction);
            AddParameter(command, "@Protected", Reencrypt(protectedValue, oldProvider, newProvider, _password));
            AddParameter(command, "@KdfSalt", Convert.ToBase64String(newProvider.GetSalt()));
            AddParameter(command, "@KdfIterations", newProvider.KeyDerivationIterations);
            AddParameter(command, "@ConfVersion", _version.ToString());
            command.ExecuteNonQuery();
        }

        private DbCommand Command(string sql, DbTransaction transaction)
        {
            DbCommand command = _databaseConnector.DbCommand(sql);
            command.Transaction = transaction;
            return command;
        }

        private static void AddParameter(DbCommand command, string name, object value)
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
    }
}
