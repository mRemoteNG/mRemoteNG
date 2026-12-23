using System.Data;
using System.Data.Common;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;

// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteNG.Config.DatabaseConnectors
{
    public class MySqlDatabaseConnector : IDatabaseConnector
    {
        private DbConnection _dbConnection { get; set; } = default(MySqlConnection);
        private string _dbConnectionString = "";
        private readonly string _dbHost;
        private readonly string _dbPort;
        private readonly string _dbName;
        private readonly string _dbUsername;
        private readonly string _dbPassword;

        public DbConnection DbConnection()
        {
            return _dbConnection;
        }

        public DbCommand DbCommand(string dbCommand)
        {
            return new MySqlCommand(dbCommand, (MySqlConnection) _dbConnection);
        }

        public bool IsConnected => (_dbConnection.State == ConnectionState.Open);

        public MySqlDatabaseConnector(string host, string database, string username, string password)
        {
            // TODO: add custom port handling?
            string[] hostParts = host.Split(new char[]{':'}, 2);
            _dbHost = hostParts[0];
            _dbPort = (hostParts.Length == 2)?hostParts[1]:"3306";
            _dbName = database;
            _dbUsername = username;
            _dbPassword = password;
            Initialize();
        }

        private void Initialize()
        {
            BuildSqlConnectionString();
            _dbConnection = new MySqlConnection(_dbConnectionString);
        }

        private void BuildSqlConnectionString()
        {
            // A builder escapes values, so a ';' in a password can no longer inject extra connection options.
            _dbConnectionString = new MySqlConnectionStringBuilder
            {
                Server = _dbHost,
                Port = uint.TryParse(_dbPort, out uint port) ? port : 3306,
                Database = _dbName,
                UserID = _dbUsername,
                Password = _dbPassword,
                // Same fix as CVE-2026-87867 for MSSQL: TLS is mandatory and the certificate is verified
                // unless the user explicitly opts out with "Trust server certificate".
                SslMode = Properties.OptionsDBsPage.Default.SQLTrustServerCertificate
                    ? MySqlSslMode.Required
                    : MySqlSslMode.VerifyFull
            }.ConnectionString;
        }
        
        public void Connect()
        {
            _dbConnection.Open();
        }

        public async Task ConnectAsync()
        {
            await _dbConnection.OpenAsync();
        }

        public void Disconnect()
        {
            _dbConnection.Close();
        }

        public void AssociateItemToThisConnector(DbCommand dbCommand)
        {
            dbCommand.Connection = (MySqlConnection) _dbConnection;
        }

        public void Dispose()
        {
            Dispose(true);
        }
        private void Dispose(bool itIsSafeToFreeManagedObjects)
        {
            if (!itIsSafeToFreeManagedObjects) return;
            _dbConnection.Close();
            _dbConnection.Dispose();
        }
    }
}