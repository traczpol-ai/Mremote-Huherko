using System;
using System.Collections.Generic;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DatabaseConnectors;

/// <summary>
/// The server certificate of Microsoft SQL Server is verified unless the user chose to trust it:
/// accepting any certificate lets a machine in the middle pose as the server (#3361).
/// No server is contacted; the tests read the connection string the connector built.
/// </summary>
public class MSSqlDatabaseConnectorTests
{
    private const string Password = "not-a-real-password";

    private Func<string, bool> _isInstalled;

    [SetUp]
    public void Setup()
    {
        _isInstalled = SqlServerOdbcDriver.IsInstalled;
        SqlServerOdbcDriver.IsInstalled = _ => true;
    }

    [TearDown]
    public void Teardown() => SqlServerOdbcDriver.IsInstalled = _isInstalled;

    private static Dictionary<string, string> ConnectionStringOf(IDatabaseConnector connector)
    {
        using (connector)
            return Parse(connector.DbConnection().ConnectionString);
    }

    /// <summary>
    /// Reads a connection string by the rules of ODBC: a value in braces ends at a single closing brace, any other
    /// one at the semicolon, and the first of two equal keywords counts.
    /// </summary>
    private static Dictionary<string, string> Parse(string text)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        int position = 0;
        while (position < text.Length)
        {
            int equals = text.IndexOf('=', position);
            string keyword = text[position..equals];
            position = equals + 1;
            string value = "";
            if (position < text.Length && text[position] == '{')
            {
                for (position++; text[position] != '}' || (position + 1 < text.Length && text[position + 1] == '}'); position++)
                {
                    if (text[position] == '}') position++;
                    value += text[position];
                }

                position++;
                Assert.That(position == text.Length || text[position] == ';', Is.True, "text behind a value in braces");
            }
            else
            {
                int end = text.IndexOf(';', position);
                if (end < 0) end = text.Length;
                value = text[position..end];
                position = end;
            }

            values.TryAdd(keyword, value);
            position++;
        }

        return values;
    }

    // An empty user name is Windows authentication, any other is a SQL Server login
    [TestCase("huherko_login")]
    [TestCase("")]
    public void ServerCertificateIsVerifiedByDefault(string username)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "HuherkoRemote", username, Password));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString["Encrypt"], Is.EqualTo("yes"));
            Assert.That(connectionString["TrustServerCertificate"], Is.EqualTo("no"));
        });
    }

    [TestCase("huherko_login", true)]
    [TestCase("huherko_login", false)]
    [TestCase("", true)]
    [TestCase("", false)]
    public void ServerCertificateIsTrustedOnlyWhenTheUserChoseIt(string username, bool trustServerCertificate)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "HuherkoRemote", username, Password, trustServerCertificate));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString["Encrypt"], Is.EqualTo("yes"));
            Assert.That(connectionString["TrustServerCertificate"], Is.EqualTo(trustServerCertificate ? "yes" : "no"));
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
    [TestCase("fe80::1,1500", "fe80::1,1500")]
    [TestCase("[fe80::1%4]", "fe80::1%4")]
    [TestCase("[fe80::1]:1500", "fe80::1,1500")]
    [TestCase("tcp:[fe80::1],1500", "tcp:fe80::1,1500")]
    public void SqlServerLoginUsesTheServerAsTyped(string server, string dataSource)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector(server, "HuherkoRemote", "huherko_login", Password));

        Assert.That(connectionString["Server"], Is.EqualTo(dataSource));
    }

    [TestCase("sql01", "sql01")]
    [TestCase("sql01:1500", "sql01,1500")]
    [TestCase("sql01,1500", "sql01,1500")]
    [TestCase(@"sql01\PROD", @"sql01\PROD")]
    [TestCase(@"(localdb)\MSSQLLocalDB", @"(localdb)\MSSQLLocalDB")]
    public void WindowsAuthenticationUsesTheServerAsTyped(string server, string dataSource)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector(server, "HuherkoRemote", "", ""));

        Assert.That(connectionString["Server"], Is.EqualTo(dataSource));
    }

    // The tree is written over the same connection, which a read-only replica refuses.
    [TestCase("huherko_login", true, "ReadOnly")]
    [TestCase("huherko_login", false, "ReadWrite")]
    [TestCase("", true, "ReadOnly")]
    [TestCase("", false, "ReadWrite")]
    public void OnlyTheReadOnlyOptionAsksForAReadOnlyConnection(string username, bool readOnly, string intent)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnector(
            "mssql", "sql01", "HuherkoRemote", username, Password, false, readOnly));

        Assert.That(connectionString["ApplicationIntent"], Is.EqualTo(intent));
    }

    [Test]
    public void SqlServerLoginSignsInWithTheUserNameAndPassword()
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "HuherkoRemote", "huherko_login", Password, true));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.ContainsKey("Trusted_Connection"), Is.False);
            Assert.That(connectionString["UID"], Is.EqualTo("huherko_login"));
            Assert.That(connectionString["PWD"], Is.EqualTo(Password));
        });
    }

    [Test]
    public void WindowsAuthenticationSendsNoCredentials()
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(
            new MSSqlDatabaseConnector("sql01.example.local", "HuherkoRemote", "", Password, true));

        Assert.Multiple(() =>
        {
            Assert.That(connectionString["Trusted_Connection"], Is.EqualTo("yes"));
            Assert.That(connectionString.ContainsKey("UID"), Is.False);
            Assert.That(connectionString.ContainsKey("PWD"), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FactoryPassesTheChoiceToTheConnector(bool trustServerCertificate)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnector(
            "mssql", "sql01.example.local", "HuherkoRemote", "", "", trustServerCertificate));

        Assert.That(connectionString["TrustServerCertificate"], Is.EqualTo(trustServerCertificate ? "yes" : "no"));
    }

    // Every value is given back as it was typed, and none of them adds or replaces a keyword.
    [TestCase("a;Encrypt=no;TrustServerCertificate=yes")]
    [TestCase("a};Encrypt=no;TrustServerCertificate=yes;x={b")]
    [TestCase("}")]
    [TestCase("}}")]
    [TestCase("{")]
    [TestCase("{abc}")]
    [TestCase("{a};Encrypt=no;{b}")]
    [TestCase("=a=b")]
    [TestCase(" with spaces ")]
    [TestCase("\"quoted\" 'value'")]
    [TestCase("zażółć ?@x")]
    public void AValueCannotLeaveItsPlaceInTheConnectionString(string value)
    {
        Dictionary<string, string> connectionString = ConnectionStringOf(new MSSqlDatabaseConnector("sql01\\" + value, value, value, value));
        string[] expected = ["Driver", "Encrypt", "TrustServerCertificate", "ApplicationIntent", "MARS_Connection", "APP", "Server", "Database", "UID", "PWD"];

        Assert.Multiple(() =>
        {
            Assert.That(connectionString.Keys, Is.EquivalentTo(expected));
            Assert.That(connectionString["Encrypt"], Is.EqualTo("yes"));
            Assert.That(connectionString["TrustServerCertificate"], Is.EqualTo("no"));
            Assert.That(connectionString["Server"], Is.EqualTo(("sql01\\" + value).Trim()));
            Assert.That(connectionString["Database"], Is.EqualTo(value));
            Assert.That(connectionString["UID"], Is.EqualTo(value));
            Assert.That(connectionString["PWD"], Is.EqualTo(value));
        });
    }

    // The driver reads up to this character and would miss the rest.
    [Test]
    public void ANullCharacterIsRefusedWithoutNamingTheValue()
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(() => _ = new MSSqlDatabaseConnector("sql01", "db", "user", "secret\0"));

        Assert.That(ex.Message, Does.Not.Contain("secret"));
    }

    [Test]
    public void WithoutADatabaseNameTheServerChooses()
    {
        Assert.That(ConnectionStringOf(new MSSqlDatabaseConnector("sql01", "", "", "")).ContainsKey("Database"), Is.False);
    }

    // LocalDB offers no encryption. A name that only looks like it is not trusted.
    [TestCase(@"(localdb)\MSSQLLocalDB", "no")]
    [TestCase(@"(LocalDB)\Other", "no")]
    [TestCase("(localdb)", "yes")]
    [TestCase(@"localdb\MSSQLLocalDB", "yes")]
    [TestCase(@"sql01\(localdb)\x", "yes")]
    [TestCase("(local)", "yes")]
    public void OnlyLocalDbIsOpenedWithoutEncryption(string server, string encrypt)
    {
        Assert.That(ConnectionStringOf(new MSSqlDatabaseConnector(server, "db", "", ""))["Encrypt"], Is.EqualTo(encrypt));
    }

    [TestCase(true, true, "ODBC Driver 18 for SQL Server")]
    [TestCase(true, false, "ODBC Driver 18 for SQL Server")]
    [TestCase(false, true, "ODBC Driver 17 for SQL Server")]
    public void Driver18IsPreferred(bool has18, bool has17, string expected)
    {
        SqlServerOdbcDriver.IsInstalled = name => name.Contains("18") ? has18 : has17;

        Assert.That(ConnectionStringOf(new MSSqlDatabaseConnector("sql01", "db", "", ""))["Driver"], Is.EqualTo(expected));
    }

    [Test]
    public void AMissingDriverIsReportedWhenConnectingWithTheAddressOfMicrosoft()
    {
        SqlServerOdbcDriver.IsInstalled = _ => false;
        using MSSqlDatabaseConnector connector = new("sql01", "db", "user", Password);

        SqlServerOdbcDriverMissingException ex = Assert.Throws<SqlServerOdbcDriverMissingException>(connector.Connect);

        Assert.Multiple(() =>
        {
            Assert.That(ex.Message, Does.Contain("https://learn.microsoft.com/sql/connect/odbc/download-odbc-driver-for-sql-server"));
            Assert.That(ex.ToString(), Does.Not.Contain(Password));
            Assert.That(DatabaseConnectionTester.ResultFor(ex), Is.EqualTo(ConnectionTestResult.OdbcDriverMissing));
        });
    }

    [Test]
    public void ParametersAreSentInTheOrderOfTheText()
    {
        using MSSqlDatabaseConnector connector = new("sql01", "db", "", "");
        using System.Data.Common.DbCommand command = connector.ParameterizedCommand(
            "SELECT @Second, @First, @Second", ("@First", "1"), ("@Second", null));

        Assert.Multiple(() =>
        {
            Assert.That(command.CommandText, Is.EqualTo("SELECT ?, ?, ?"));
            Assert.That(command.Parameters.Count, Is.EqualTo(3));
            Assert.That(command.Parameters[0].Value, Is.EqualTo(DBNull.Value));
            Assert.That(command.Parameters[1].Value, Is.EqualTo("1"));
        });
    }

    [Test]
    public void MySqlKeepsItsNamedParameters()
    {
        using MySqlDatabaseConnector connector = new("sql01", "db", "user", Password);
        using System.Data.Common.DbCommand command = connector.ParameterizedCommand("SELECT @First", ("@First", "1"));

        Assert.That(command.CommandText, Is.EqualTo("SELECT @First"));
        Assert.That(command.Parameters["@First"].Value, Is.EqualTo("1"));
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
            settings.SQLDatabaseName = "HuherkoRemote";
            settings.SQLUser = "";
            settings.SQLPass = "";

            settings.SQLTrustServerCertificate = true;
            Assert.That(ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnectorFromSettings())["TrustServerCertificate"], Is.EqualTo("yes"));

            settings.SQLTrustServerCertificate = false;
            Assert.That(ConnectionStringOf(DatabaseConnectorFactory.DatabaseConnectorFromSettings())["TrustServerCertificate"], Is.EqualTo("no"));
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
