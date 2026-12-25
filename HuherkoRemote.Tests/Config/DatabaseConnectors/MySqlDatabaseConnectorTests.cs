using System;
using System.Data.Common;
using System.Security.Authentication;
using System.Threading.Tasks;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using MySql.Data.MySqlClient;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DatabaseConnectors;

/// <summary>The certificate of a MySQL server is verified unless the user chose to trust it.</summary>
[NonParallelizable]
public class MySqlDatabaseConnectorTests
{
    private const string Password = "not-a-real-password";

    private static readonly string Server = Environment.GetEnvironmentVariable("HUHERKO_TEST_MYSQL") ?? "";

    private static MySqlConnectionStringBuilder ConnectionStringOf(IDatabaseConnector connector)
    {
        using (connector)
            return new MySqlConnectionStringBuilder(connector.DbConnection().ConnectionString);
    }

    [Test]
    public void ServerCertificateIsVerifiedByDefault()
    {
        Assert.That(ConnectionStringOf(new MySqlDatabaseConnector("db01.example.local", "huherko", "anna", Password)).SslMode,
            Is.EqualTo(MySqlSslMode.VerifyFull));
    }

    [TestCase(true, MySqlSslMode.Preferred)]
    [TestCase(false, MySqlSslMode.VerifyFull)]
    public void TheFactoryPassesTheChoiceOn(bool trustServerCertificate, MySqlSslMode expected)
    {
        Assert.That(ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnector("mysql", "db01.example.local", "huherko", "anna", Password, trustServerCertificate)).SslMode,
            Is.EqualTo(expected));

        OptionsDBsPage settings = OptionsDBsPage.Default;
        (string type, string host, bool trust) = (settings.SQLServerType, settings.SQLHost, settings.SQLTrustServerCertificate);
        try
        {
            (settings.SQLServerType, settings.SQLHost, settings.SQLTrustServerCertificate) = ("mysql", "db01.example.local", trustServerCertificate);
            Assert.That(ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnectorFromSettings()).SslMode, Is.EqualTo(expected));
        }
        finally
        {
            (settings.SQLServerType, settings.SQLHost, settings.SQLTrustServerCertificate) = (type, host, trust);
        }
    }

    [TestCase("db01.example.local", "db01.example.local", 3306u)]
    [TestCase("db01.example.local:3307", "db01.example.local", 3307u)]
    public void ThePortIsTakenFromTheServer(string host, string server, uint port)
    {
        MySqlConnectionStringBuilder connectionString = ConnectionStringOf(new MySqlDatabaseConnector(host, "huherko", "anna", Password));

        Assert.That((connectionString.Server, connectionString.Port), Is.EqualTo((server, port)));
    }

    [TestCase("a;SslMode=Disabled;Server=other.example.local")]
    [TestCase("a\";Port=1;\"")]
    [TestCase("a';Port=1;'")]
    [TestCase(" a=b \"c' ")]
    [TestCase("{a}")]
    [TestCase("")]
    public void AValueCannotSetAnotherOption(string value)
    {
        MySqlConnectionStringBuilder connectionString = ConnectionStringOf(new MySqlDatabaseConnector("db01.example.local", value, value, value));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.Password, Is.EqualTo(value));
            Assert.That(connectionString.UserID, Is.EqualTo(value));
            Assert.That(connectionString.Database, Is.EqualTo(value));
            Assert.That(connectionString.Server, Is.EqualTo("db01.example.local"));
            Assert.That(connectionString.Port, Is.EqualTo(3306u));
            Assert.That(connectionString.SslMode, Is.EqualTo(MySqlSslMode.VerifyFull));
        });
    }

    // The server of the validation workflow has the certificate that MySQL makes for itself.
    [Test]
    [Category("MySql")]
    public async Task ASelfSignedCertificateIsOnlyAcceptedIfTheUserTrustsIt()
    {
        RequireServer();
        DatabaseConnectionTester tester = new();

        Assert.That(await tester.TestConnectivity("mysql", Server, "mysql", "root", "", false), Is.EqualTo(ConnectionTestResult.ServerCertificateNotTrusted));
        Assert.That(await tester.TestConnectivity("mysql", Server, "mysql", "root", "", true), Is.EqualTo(ConnectionTestResult.ConnectionSucceded));

        // What loading the connections shows, instead of the error of the client about a file.
        using MySqlDatabaseConnector untrusted = new(Server, "mysql", "root", "");
        Assert.That(untrusted.Connect, Throws.TypeOf<AuthenticationException>().With.Message.EqualTo(Language.ServerCertificateNotTrusted));

        using IDatabaseConnector trusted = Connect("root", "");
        using DbCommand cipher = trusted.DbCommand("SELECT VARIABLE_VALUE FROM performance_schema.session_status WHERE VARIABLE_NAME = 'Ssl_cipher'");
        Assert.That(cipher.ExecuteScalar(), Is.Not.Empty, "The connection is not encrypted.");
    }

    [Test]
    [Category("MySql")]
    public void APasswordWithSpecialCharactersSignsIn()
    {
        RequireServer();
        const string user = "huherko_test_quoting", password = "a;Port=1;\"b=c";
        using IDatabaseConnector root = Connect("root", "");
        Execute(root, $"CREATE USER '{user}'@'%' IDENTIFIED BY '{password}'");
        try
        {
            using MySqlDatabaseConnector connector = new(Server, "", user, password, trustServerCertificate: true);
            Assert.That(connector.Connect, Throws.Nothing);
            Assert.That(connector.IsConnected, Is.True);
        }
        finally
        {
            Execute(root, $"DROP USER '{user}'@'%'");
        }
    }

    private static void RequireServer()
    {
        if (Server.Length == 0)
            Assert.Ignore("HUHERKO_TEST_MYSQL does not name a MySQL server.");
    }

    private static IDatabaseConnector Connect(string user, string password)
    {
        MySqlDatabaseConnector connector = new(Server, "mysql", user, password, trustServerCertificate: true);
        connector.Connect();
        return connector;
    }

    private static void Execute(IDatabaseConnector connector, string sql)
    {
        using DbCommand command = connector.DbCommand(sql);
        command.ExecuteNonQuery();
    }
}
