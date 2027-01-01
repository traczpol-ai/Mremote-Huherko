using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DatabaseConnectors;

/// <summary>
/// What the ODBC driver makes of the connection string, seen from the server: LocalDB has neither a network port nor
/// encryption, so these tests answer as a SQL Server does up to the login.
/// </summary>
[TestFixtureSource(typeof(SqlServerTestDrivers), nameof(SqlServerTestDrivers.Installed))]
[NonParallelizable]
[Category("SqlServer")]
public class SqlServerWireTests(string driver)
{
    private const string Password = "Zażółć;Encrypt=no}{=";
    private IDisposable _driver;

    [SetUp]
    public void Setup() => _driver = SqlServerTestDrivers.Use(driver);

    [TearDown]
    public void Teardown() => _driver?.Dispose();

    [TestCase(false)]
    [TestCase(true)]
    public async Task ACertificateNobodyTrustsStopsTheLoginUnlessTheUserAcceptsIt(bool trust)
    {
        using FakeSqlServer server = new(IPAddress.Loopback);

        ConnectionTestResult result = await new DatabaseConnectionTester()
            .TestConnectivity("mssql", $"127.0.0.1,{server.Port}", "db", "user", Password, trust);

        Assert.Multiple(() =>
        {
            Assert.That(server.RequestedEncryption, Is.EqualTo(1), "encryption was not asked for");
            if (trust)
            {
                Assert.That(server.Encrypted, Is.True);
                Assert.That(server.ReceivedLogin, Is.Not.Null, server.Failure);
            }
            else
            {
                Assert.That(server.ReceivedLogin, Is.Null, "the login was sent to a server that was not verified");
                Assert.That(result, Is.EqualTo(ConnectionTestResult.ServerCertificateNotTrusted));
            }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TheLoginArrivesAsItWasTyped(bool readOnly)
    {
        using FakeSqlServer server = new(IPAddress.Loopback);
        using MSSqlDatabaseConnector connector = new($"127.0.0.1:{server.Port}", "baza ąę;}", "użytkownik=x", Password, true, readOnly);

        Assert.Catch(connector.Connect);

        Assert.That(server.ReceivedLogin, Is.Not.Null, server.Failure);
        // compared as a flag: a failure must not print the password
        Assert.That(server.ReceivedLogin.Password == Password, Is.True, "password");
        Assert.That(server.ReceivedLogin with { Password = "" },
            Is.EqualTo(new FakeSqlServer.Login("użytkownik=x", "", "Huherko Remote", "baza ąę;}", readOnly)));
    }

    // Only if the user chose it, and never together with a check of the certificate that nobody made.
    [Test]
    public void OptionalEncryptionIsNotAskedFor()
    {
        using FakeSqlServer server = new(IPAddress.Loopback);
        using MSSqlDatabaseConnector connector = new($"127.0.0.1:{server.Port}", "db", "user", Password, false,
            options: new DatabaseConnectionOptions { Encryption = DatabaseEncryption.Optional });

        Assert.Catch(connector.Connect);

        Assert.That(server.RequestedEncryption, Is.Not.EqualTo(1), server.Failure);
    }

    [Test]
    public void TheNetworkProtocolIsPutInFrontOfTheServer()
    {
        using FakeSqlServer server = new(IPAddress.Loopback);
        using MSSqlDatabaseConnector connector = new($"127.0.0.1:{server.Port}", "db", "user", Password, true,
            options: new DatabaseConnectionOptions { NetworkProtocol = DatabaseNetworkProtocol.Tcp, Encryption = DatabaseEncryption.Mandatory });

        Assert.Catch(connector.Connect);

        Assert.That(server.ReceivedLogin?.User, Is.EqualTo("user"), server.Failure);
    }

    [TestCase("127.0.0.1:{0}")]
    [TestCase("127.0.0.1,{0}")]
    [TestCase("tcp:127.0.0.1,{0}")]
    [TestCase(@"127.0.0.1\IGNORED,{0}")]
    [TestCase("::1,{0}")]
    [TestCase("tcp:::1,{0}")]
    [TestCase("[::1]:{0}")]
    [TestCase("tcp:[::1],{0}")]
    public void TheServerIsReachedAtTheTypedAddress(string address)
    {
        using FakeSqlServer server = new(address.Contains("::1") ? IPAddress.IPv6Loopback : IPAddress.Loopback);
        using MSSqlDatabaseConnector connector = new(string.Format(address, server.Port), "db", "user", Password, true);

        Assert.Catch(connector.Connect);

        Assert.That(server.ReceivedLogin?.User, Is.EqualTo("user"), server.Failure);
    }

    // SQL Server Browser tells the port of a named instance.
    [Test]
    public async Task ANamedInstanceIsLookedUp()
    {
        using FakeSqlServer server = new(IPAddress.Loopback);
        using UdpClient browser = new(new IPEndPoint(IPAddress.Loopback, 1434));
        Task<string> asked = Task.Run(async () =>
        {
            UdpReceiveResult request = await browser.ReceiveAsync();
            byte[] text = Encoding.ASCII.GetBytes($"ServerName;TEST;InstanceName;PROD;IsClustered;No;Version;16.0.1000.6;tcp;{server.Port};;");
            byte[] answer = [5, (byte)text.Length, 0, .. text];
            await browser.SendAsync(answer, request.RemoteEndPoint);
            return Encoding.ASCII.GetString(request.Buffer, 1, request.Buffer.Length - 1).TrimEnd('\0');
        });
        using MSSqlDatabaseConnector connector = new(@"127.0.0.1\PROD", "db", "user", Password, true);

        Assert.Catch(connector.Connect);

        Assert.That(server.ReceivedLogin?.User, Is.EqualTo("user"), server.Failure);
        Assert.That(await asked, Is.EqualTo("PROD").IgnoreCase);
    }
}
