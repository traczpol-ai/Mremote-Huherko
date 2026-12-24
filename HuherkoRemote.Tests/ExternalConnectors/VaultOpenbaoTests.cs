using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using ExternalConnectors.VO;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>The connector for HashiCorp Vault and OpenBao against made-up answers in the format of their HTTP API.</summary>
public class VaultOpenbaoTests
{
    private const string Server = "https://vault.example.local:8200";
    private const string Token = "hvs.made-up-token";
    private const int Kv = 0, LdapDynamic = 1, LdapStatic = 2, SshOtp = 3;

    private FakeHttpServer _server;

    [SetUp]
    public void Setup() => _server = new FakeHttpServer();

    [TearDown]
    public void Teardown() => _server.Dispose();

    [TestCase("true", true)]
    [TestCase("false", false)]
    public void TheConnectionTestAsksWhetherTheServerIsInitialized(string value, bool expected)
    {
        _server.Answer($$"""{ "initialized": {{value}} }""");
        using VaultOpenbaoClient client = Client();

        Assert.That(client.IsInitializedAsync().Result, Is.EqualTo(expected));
        Assert.That(Sent(), Is.EqualTo(new[] { $"GET {Server}/v1/sys/init" }));
    }

    [Test]
    public void AKeyValueSecretIsReadForSsh()
    {
        AnswerMount("kv").Answer(KeyValue("""{ "root": "p\u00e4ss \"w\"", "other": "x" }"""));
        using VaultOpenbaoClient client = Client();

        Assert.That(VaultOpenbao.ReadPasswordSSH(client, Kv, "secret", "servers/web", "root"), Is.EqualTo("päss \"w\""));
        Assert.That(Sent(), Is.EqualTo(new[] { $"GET {Server}/v1/sys/mounts/secret", $"GET {Server}/v1/secret/data/servers/web" }));
        Assert.That(_server.Requests.Select(request => request.Headers["X-Vault-Token"]), Is.All.EqualTo(Token));
    }

    [Test]
    public void AKeyValueSecretIsReadForRdpAndTheUserNameStays()
    {
        AnswerMount("kv").Answer(KeyValue("""{ "anna": "secret1" }"""));
        using VaultOpenbaoClient client = Client();
        string username = "anna";

        VaultOpenbao.ReadPasswordRDP(client, Kv, "secret", "web", ref username, out string password);

        Assert.That((username, password), Is.EqualTo(("anna", "secret1")));
    }

    [TestCase("12345", "12345")]
    [TestCase("null", "")]
    public void ValuesThatAreNotTextAreReadToo(string value, string expected)
    {
        _server.Answer(KeyValue($$"""{ "root": {{value}} }"""));
        using VaultOpenbaoClient client = Client();

        Assert.That(client.ReadKeyValueAsync("secret", "web", "root").Result, Is.EqualTo(expected));
    }

    [TestCase(LdapDynamic, "creds")]
    [TestCase(LdapStatic, "static-cred")]
    public void LdapCredentialsReplaceTheUserName(int engine, string path)
    {
        AnswerMount("ldap").Answer("""{ "lease_duration": 3600, "data": { "username": "v_token_web_1", "password": "generated" } }""");
        using VaultOpenbaoClient client = Client();
        string username = "";

        VaultOpenbao.ReadPasswordRDP(client, engine, "ldap", "web", ref username, out string password);

        Assert.That((username, password), Is.EqualTo(("v_token_web_1", "generated")));
        Assert.That(Sent().Last(), Is.EqualTo($"GET {Server}/v1/ldap/{path}/web"));
    }

    [TestCase("192.0.2.10")]
    [TestCase("2001:db8::1")]
    public void AnSshOneTimePasswordIsCreatedForTheAddress(string address)
    {
        AnswerMount("ssh").Answer("""{ "data": { "key": "2f7e25a2-24c9-4b7b-0d35-27d5e5203a5c", "key_type": "otp", "port": 22 } }""");
        using VaultOpenbaoClient client = Client();

        Assert.That(VaultOpenbao.ReadOtpSSH(client, "ssh", "otp_role", "ubuntu", address), Is.EqualTo("2f7e25a2-24c9-4b7b-0d35-27d5e5203a5c"));
        Assert.That(Sent().Last(), Is.EqualTo($"POST {Server}/v1/ssh/creds/otp_role"));
        Assert.That(_server.Requests.Last().Headers["Content-Type"], Does.StartWith("application/json"));
        Dictionary<string, string> body = JsonSerializer.Deserialize<Dictionary<string, string>>(_server.Requests.Last().Body);
        Assert.That(body, Is.EquivalentTo(new Dictionary<string, string> { ["ip"] = address, ["username"] = "ubuntu" }));
    }

    [Test]
    public void AHostNameIsResolvedForAnSshOneTimePassword()
    {
        AnswerMount("ssh").Answer("""{ "data": { "key": "otp" } }""");
        using VaultOpenbaoClient client = Client();

        VaultOpenbao.ReadOtpSSH(client, "ssh", "otp_role", "ubuntu", "localhost");

        string ip = JsonSerializer.Deserialize<Dictionary<string, string>>(_server.Requests.Last().Body)["ip"];
        Assert.That(IPAddress.IsLoopback(IPAddress.Parse(ip)));
    }

    [TestCase("kv", LdapStatic, "Backend of type kv does not match expected type 2")]
    [TestCase("ldap", Kv, "Backend of type ldap does not match expected type 0")]
    [TestCase("ssh", LdapDynamic, "Backend of type ssh does not match expected type 1")]
    [TestCase("other", SshOtp, "Backend of type 3 is not supported")]
    public void AnEngineOfAnotherTypeIsRefused(string type, int engine, string message)
    {
        AnswerMount(type);
        using VaultOpenbaoClient client = Client();
        string username = "";

        Assert.That(() => VaultOpenbao.ReadPasswordRDP(client, engine, "mount", "role", ref username, out _),
            Throws.TypeOf<VaultOpenbaoException>().With.Message.EqualTo(message));
        Assert.That(_server.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public void LdapIsNotSupportedForSsh()
    {
        AnswerMount("ldap");
        using VaultOpenbaoClient client = Client();

        Assert.That(() => VaultOpenbao.ReadPasswordSSH(client, LdapStatic, "ldap", "role", "root"),
            Throws.TypeOf<VaultOpenbaoException>().With.Message.EqualTo("Backend of type 2 is not supported"));
    }

    // The callers catch VaultOpenbaoException and go on without a password. Other errors stop the connection.
    [Test]
    public void AnErrorOfTheServerKeepsItsTextAndStopsTheConnection()
    {
        const string text = """{"errors":["permission denied"]}""";
        _server.Answer(text, HttpStatusCode.Forbidden);
        using VaultOpenbaoClient client = Client();

        AggregateException error = Assert.Throws<AggregateException>(() => VaultOpenbao.ReadPasswordSSH(client, Kv, "secret", "web", "root"));

        Assert.That(error!.InnerException, Is.TypeOf<VaultOpenbaoApiException>().With.Message.EqualTo(text));
        Assert.That(((VaultOpenbaoApiException)error.InnerException)!.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(error.Message, Does.Contain("permission denied"));
    }

    [Test]
    public void AnErrorWithoutTextNamesTheStatus()
    {
        _server.Answer("", HttpStatusCode.NotFound);
        using VaultOpenbaoClient client = Client();

        Assert.That(() => client.GetMountTypeAsync("secret"), Throws.TypeOf<VaultOpenbaoApiException>().With.Message.EqualTo("HTTP 404 Not Found"));
    }

    [Test]
    public void ErrorsDoNotShowTheToken()
    {
        _server.Answer($"Bad request with X-Vault-Token: {Token}", HttpStatusCode.BadRequest);
        using VaultOpenbaoClient client = Client();
        using VaultOpenbaoClient brokenToken = Client(token: Token + "\nsecond line");

        Assert.That(client.GetMountTypeAsync("secret").ContinueWith(task => task.Exception!.ToString()).Result,
            Does.Contain("X-Vault-Token: ***").And.Not.Contain(Token));
        Assert.That(brokenToken.GetMountTypeAsync("secret").ContinueWith(task => task.Exception!.ToString()).Result, Does.Not.Contain(Token));
    }

    [Test]
    public void AnAnswerThatIsNotJsonIsReportedWithoutItsText()
    {
        _server.Answer("<html>made-up password</html>");
        using VaultOpenbaoClient client = Client();

        Assert.That(() => client.ReadKeyValueAsync("secret", "web", "root"),
            Throws.TypeOf<VaultOpenbaoApiException>().With.Message.EqualTo("The answer of the server to GET v1/secret/data/web is not valid JSON"));
    }

    [Test]
    public void AMissingValueNamesItsKeyOnly()
    {
        _server.Answer(KeyValue("""{ "other": "made-up password" }"""));
        using VaultOpenbaoClient client = Client();

        Assert.That(() => client.ReadKeyValueAsync("secret", "web", "root"),
            Throws.TypeOf<KeyNotFoundException>().With.Message.Contain("'root'").And.Message.Not.Contain("made-up password"));
    }

    [TestCase("https://vault.example.local", "https://vault.example.local/v1/")]
    [TestCase("https://vault.example.local/ui", "https://vault.example.local/v1/")]
    [TestCase("https://proxy.example.local/vault/", "https://proxy.example.local/vault/v1/")]
    public void NamesAreEscapedAndMountsCanBeNested(string server, string api)
    {
        _server.Answer(KeyValue("""{ "root": "x" }"""));
        using VaultOpenbaoClient client = Client(server);

        _ = client.ReadKeyValueAsync("/team a/kv/", "web #1?/ü", "root").Result;

        Assert.That(Sent(), Is.EqualTo(new[] { $"GET {api}team%20a/kv/data/web%20%231%3F/%C3%BC" }));
    }

    [TestCase("")]
    [TestCase("vault.example.local")]
    [TestCase("ftp://vault.example.local")]
    public void AnAddressThatIsNotHttpIsRefused(string server) =>
        Assert.That(() => Client(server), Throws.InstanceOf<UriFormatException>());

    private VaultOpenbaoClient Client(string server = Server, string token = Token) => new(server, token, _server);

    private IEnumerable<string> Sent() => _server.Requests.Select(request => $"{request.Method} {request.Url}");

    private FakeHttpServer AnswerMount(string type) =>
        _server.Answer($$"""{ "type": "{{type}}", "data": { "type": "{{type}}", "accessor": "acc_1", "config": { "max_lease_ttl": 0 }, "options": null } }""");

    private static string KeyValue(string data) =>
        $$"""{ "lease_id": "", "renewable": false, "data": { "data": {{data}}, "metadata": { "destroyed": false, "version": 2 } }, "warnings": null }""";
}
