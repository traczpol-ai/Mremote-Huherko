using Microsoft.Data.SqlClient;
using mRemoteNG.Config.DatabaseConnectors;
using mRemoteNG.Properties;
using NUnit.Framework;

namespace mRemoteNGTests.Config.DatabaseConnectors;

/// <summary>
/// The server certificate of Microsoft SQL Server is verified unless the user chose to trust it:
/// accepting any certificate lets a machine in the middle pose as the server (#3361).
/// No server is contacted; the tests read the connection string the connector built.
/// </summary>
public class MSSqlDatabaseConnectorTests
{
    private const string Password = "not-a-real-password";

    private static SqlConnectionStringBuilder ConnectionStringOf(IDatabaseConnector connector)
    {
        using (connector)
            return new SqlConnectionStringBuilder(connector.DbConnection().ConnectionString);
    }

    // An empty user name is Windows authentication, any other is a SQL Server login
    [TestCase("mrng_login")]
    [TestCase("")]
    public void ServerCertificateIsVerifiedByDefault(string username)
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "mRemoteNG", username, Password));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.Encrypt, Is.EqualTo(SqlConnectionEncryptOption.Mandatory));
            Assert.That(connectionString.TrustServerCertificate, Is.False);
        });
    }

    [TestCase("mrng_login", true)]
    [TestCase("mrng_login", false)]
    [TestCase("", true)]
    [TestCase("", false)]
    public void ServerCertificateIsTrustedOnlyWhenTheUserChoseIt(string username, bool trustServerCertificate)
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "mRemoteNG", username, Password, trustServerCertificate));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.Encrypt, Is.EqualTo(SqlConnectionEncryptOption.Mandatory));
            Assert.That(connectionString.TrustServerCertificate, Is.EqualTo(trustServerCertificate));
        });
    }

    [TestCase("sql01", "sql01,1433")]
    [TestCase(" sql01 ", "sql01,1433")]
    [TestCase("sql01:1500", "sql01,1500")]
    [TestCase("sql01,1500", "sql01,1500")]
    [TestCase(@"sql01\PROD", @"sql01\PROD")]
    [TestCase(@"sql01\PROD:1500", @"sql01\PROD,1500")]
    [TestCase("tcp:sql01,1500", "tcp:sql01,1500")]
    [TestCase("fe80::1", "fe80::1")]
    public void SqlServerLoginUsesTheServerAsTyped(string server, string dataSource)
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector(server, "mRemoteNG", "mrng_login", Password));

        Assert.That(connectionString.DataSource, Is.EqualTo(dataSource));
    }

    [TestCase("sql01", "sql01")]
    [TestCase("sql01:1500", "sql01,1500")]
    [TestCase("sql01,1500", "sql01,1500")]
    [TestCase(@"sql01\PROD", @"sql01\PROD")]
    [TestCase(@"(localdb)\MSSQLLocalDB", @"(localdb)\MSSQLLocalDB")]
    public void WindowsAuthenticationUsesTheServerAsTyped(string server, string dataSource)
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector(server, "mRemoteNG", "", ""));

        Assert.That(connectionString.DataSource, Is.EqualTo(dataSource));
    }

    // The tree is written over the same connection, which a read-only replica refuses.
    [TestCase("mrng_login", true, ApplicationIntent.ReadOnly)]
    [TestCase("mrng_login", false, ApplicationIntent.ReadWrite)]
    [TestCase("", true, ApplicationIntent.ReadOnly)]
    [TestCase("", false, ApplicationIntent.ReadWrite)]
    public void OnlyTheReadOnlyOptionAsksForAReadOnlyConnection(string username, bool readOnly, ApplicationIntent intent)
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnector(
            "mssql", "sql01", "mRemoteNG", username, Password, false, readOnly));

        Assert.That(connectionString.ApplicationIntent, Is.EqualTo(intent));
    }

    [Test]
    public void SqlServerLoginSignsInWithTheUserNameAndPassword()
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "mRemoteNG", "mrng_login", Password, true));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.IntegratedSecurity, Is.False);
            Assert.That(connectionString.UserID, Is.EqualTo("mrng_login"));
            Assert.That(connectionString.Password, Is.EqualTo(Password));
        });
    }

    [Test]
    public void WindowsAuthenticationSendsNoCredentials()
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "mRemoteNG", "", Password, true));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.IntegratedSecurity, Is.True);
            Assert.That(connectionString.UserID, Is.Empty);
            Assert.That(connectionString.Password, Is.Empty);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FactoryPassesTheChoiceToTheConnector(bool trustServerCertificate)
    {
        SqlConnectionStringBuilder connectionString = ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnector(
            "mssql", "sql01.example.local", "mRemoteNG", "", "", trustServerCertificate));

        Assert.That(connectionString.TrustServerCertificate, Is.EqualTo(trustServerCertificate));
    }

    [Test]
    public void TrustServerCertificateOptionIsOffByDefault()
    {
        Assert.That(OptionsDBsPage.Default.Properties["SQLTrustServerCertificate"]?.DefaultValue, Is.EqualTo("False"));
    }

    [Test]
    public void ConnectorFromSettingsUsesTheTrustServerCertificateOption()
    {
        OptionsDBsPage settings = OptionsDBsPage.Default;
        string serverType = settings.SQLServerType;
        string host = settings.SQLHost;
        string database = settings.SQLDatabaseName;
        string user = settings.SQLUser;
        string storedPassword = settings.SQLPass;
        bool trustServerCertificate = settings.SQLTrustServerCertificate;
        try
        {
            settings.SQLServerType = "mssql";
            settings.SQLHost = "sql01.example.local";
            settings.SQLDatabaseName = "mRemoteNG";
            settings.SQLUser = "";
            settings.SQLPass = "";

            settings.SQLTrustServerCertificate = true;
            Assert.That(ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnectorFromSettings()).TrustServerCertificate, Is.True);

            settings.SQLTrustServerCertificate = false;
            Assert.That(ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnectorFromSettings()).TrustServerCertificate, Is.False);
        }
        finally
        {
            settings.SQLServerType = serverType;
            settings.SQLHost = host;
            settings.SQLDatabaseName = database;
            settings.SQLUser = user;
            settings.SQLPass = storedPassword;
            settings.SQLTrustServerCertificate = trustServerCertificate;
        }
    }
}
