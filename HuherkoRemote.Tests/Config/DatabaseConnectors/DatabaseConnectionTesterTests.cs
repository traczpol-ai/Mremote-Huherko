using System;
using HuherkoRemote.Config.DatabaseConnectors;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DatabaseConnectors;

/// <summary>
/// Test connection names the reason a connection failed: a server certificate this computer does
/// not trust must be told apart from a server that cannot be reached or a login that is refused.
/// </summary>
public class DatabaseConnectionTesterTests
{
    [TestCase("A connection was successfully established with the server, but then an error occurred during the pre-login handshake. (provider: SSL Provider, error: 0 - The certificate chain was issued by an authority that is not trusted.)")]
    [TestCase("A connection was successfully established with the server, but then an error occurred during the pre-login handshake. (provider: SSL Provider, error: 0 - The target principal name is incorrect.)")]
    [TestCase("The remote certificate was rejected by the provided RemoteCertificateValidationCallback.")]
    [TestCase("Certificate failed chain validation. Error(s): 'RemoteCertificateChainErrors'.")]
    [TestCase("Certificate name mismatch. The provided 'DataSource' or 'HostNameInCertificate' does not match the name in the certificate.")]
    [TestCase("The host db01.example.local does not support SSL connections.")]
    public void UntrustedServerCertificateIsReportedAsSuch(string message)
    {
        Assert.That(DatabaseConnectionTester.ResultFor(new Exception(message)), Is.EqualTo(ConnectionTestResult.ServerCertificateNotTrusted));
    }

    [Test]
    public void UntrustedServerCertificateIsFoundInTheInnerException()
    {
        Exception ex = new("A connection was successfully established with the server, but then an error occurred during the pre-login handshake. (provider: TCP Provider, error: 35 - An internal exception was caught)",
            new System.Security.Authentication.AuthenticationException("The remote certificate was rejected by the provided RemoteCertificateValidationCallback."));

        Assert.That(DatabaseConnectionTester.ResultFor(ex), Is.EqualTo(ConnectionTestResult.ServerCertificateNotTrusted));
    }

    [TestCase("A network-related or instance-specific error occurred while establishing a connection to SQL Server. The server was not found or was not accessible.", ConnectionTestResult.ServerNotAccessible)]
    [TestCase("Cannot open database \"HuherkoRemote\" requested by the login. The login failed.", ConnectionTestResult.UnknownDatabase)]
    [TestCase("Unknown database 'huherkoremote'", ConnectionTestResult.UnknownDatabase)]
    [TestCase("Login failed for user 'huherko_login'.", ConnectionTestResult.CredentialsRejected)]
    [TestCase("Login failed for user 'certificate_reader'.", ConnectionTestResult.CredentialsRejected)]
    [TestCase("Cannot open database \"certificates\" requested by the login. The login failed.", ConnectionTestResult.UnknownDatabase)]
    [TestCase("The target principal name is incorrect.  Cannot generate SSPI context.", ConnectionTestResult.UnknownError)]
    [TestCase("Access denied for user 'huherko_login'@'localhost' (using password: YES)", ConnectionTestResult.CredentialsRejected)]
    [TestCase("Something else went wrong.", ConnectionTestResult.UnknownError)]
    public void OtherFailuresKeepTheirResult(string message, ConnectionTestResult expected)
    {
        Assert.That(DatabaseConnectionTester.ResultFor(new Exception(message)), Is.EqualTo(expected));
    }

    // The errors of the ODBC driver count by their numbers, because Windows translates the texts.
    [TestCase("08001", -2146893019, "SSL Provider: Łańcuch certyfikatów został wystawiony przez urząd, który nie jest zaufany.", ConnectionTestResult.ServerCertificateNotTrusted)]
    [TestCase("08001", -2146893022, "SSL Provider: The target principal name is incorrect.", ConnectionTestResult.ServerCertificateNotTrusted)]
    [TestCase("HY000", -2146893022, "SSPI Provider: The target principal name is incorrect.", ConnectionTestResult.UnknownError)]
    [TestCase("28000", 18456, "Login failed for user 'certificate_reader'.", ConnectionTestResult.CredentialsRejected)]
    [TestCase("42000", 4060, "Cannot open database \"certificates\" requested by the login. The login failed.", ConnectionTestResult.UnknownDatabase)]
    [TestCase("HYT00", 0, "Login timeout expired", ConnectionTestResult.ServerNotAccessible)]
    [TestCase("08001", 53, "Named Pipes Provider: Could not open a connection to SQL Server [53].", ConnectionTestResult.ServerNotAccessible)]
    [TestCase("42S02", 208, "Invalid object name 'tblRoot'.", ConnectionTestResult.UnknownError)]
    public void OdbcErrorsAreToldApartByNumber(string state, int number, string message, ConnectionTestResult expected)
    {
        Assert.That(DatabaseConnectionTester.ResultFor([(state, number, message)]), Is.EqualTo(expected));
    }

    [Test]
    public void AnUnknownDatabaseIsNotTakenForAWrongPassword()
    {
        Assert.That(DatabaseConnectionTester.ResultFor([("28000", 18456, "Login failed"), ("42000", 4060, "Cannot open database")]),
            Is.EqualTo(ConnectionTestResult.UnknownDatabase));
    }
}
