using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using ExternalConnectors;
using ExternalConnectors.CPS;
using ExternalConnectors.DSS;
using ExternalConnectors.VO;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using SecretServerAuthentication.DSS;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>The headers with the token or API key must not follow a redirect to another server.</summary>
public class ConnectorRedirectTests
{
    private const string Server = "https://vault.example.local:8200";

    [TestCase("https://other.example.local:8200/v1/sys/init")]
    [TestCase("//other.example.local:8200/v1/sys/init")]
    [TestCase("https://vault.example.local:8201/v1/sys/init")]
    [TestCase("https://vault.example.local/v1/sys/init")]
    [TestCase("http://vault.example.local:8200/v1/sys/init")]
    public void AnotherServerGetsNothing(string location)
    {
        using FakeHttpServer server = new();
        server.Redirect(location);
        using VaultOpenbaoClient client = new(Server, "made-up token", server);

        Assert.That(() => client.IsInitializedAsync(), Throws.TypeOf<RedirectRefusedException>().With.Message.Contain(Server));
        Assert.That(server.Requests, Has.Count.EqualTo(1));
    }

    [TestCase(Server, "/other/v1/sys/init", Server + "/other/v1/sys/init")]
    [TestCase(Server, "HTTPS://VAULT.example.local:8200/v1/x", Server + "/v1/x")]
    [TestCase("http://vault.example.local", "https://vault.example.local/v1/sys/init", "https://vault.example.local/v1/sys/init")]
    public void ARedirectWithinTheServerIsFollowed(string address, string location, string expected)
    {
        using FakeHttpServer server = new();
        server.Redirect(location, HttpStatusCode.MovedPermanently).Answer("""{ "initialized": true }""");
        using VaultOpenbaoClient client = new(address, "made-up token", server);

        Assert.That(client.IsInitializedAsync().Result, Is.True);
        Assert.That(server.Requests.Select(request => request.Url), Is.EqualTo(new[] { address + "/v1/sys/init", expected }));
        Assert.That(server.Requests.Select(request => request.Headers["X-Vault-Token"]), Is.All.EqualTo("made-up token"));
    }

    [Test]
    public void ARequestWithABodyIsRepeatedOnlyIfTheServerAsksForThat()
    {
        using FakeHttpServer server = new();
        server.Redirect("/v1/there").Answer("""{ "data": { "key": "otp" } }""").Redirect("/v1/there", HttpStatusCode.Found);
        using VaultOpenbaoClient client = new(Server, "made-up token", server);

        Assert.That(client.GetSshOtpAsync("ssh", "role", "192.0.2.10", "root").Result, Is.EqualTo("otp"));
        Assert.That(server.Requests[1].Method, Is.EqualTo("POST"));
        Assert.That(server.Requests[1].Body, Is.EqualTo(server.Requests[0].Body));

        Assert.That(() => client.GetSshOtpAsync("ssh", "role", "192.0.2.10", "root"),
            Throws.TypeOf<VaultOpenbaoApiException>().With.Property(nameof(VaultOpenbaoApiException.StatusCode)).EqualTo(HttpStatusCode.Found));
        Assert.That(server.Requests, Has.Count.EqualTo(3));
    }

    [Test]
    public void AnEndlessRedirectEnds()
    {
        using FakeHttpServer server = new();
        for (int i = 0; i < 20; i++) server.Redirect("/v1/sys/init");
        using VaultOpenbaoClient client = new(Server, "made-up token", server);

        Assert.That(() => client.IsInitializedAsync(), Throws.TypeOf<VaultOpenbaoApiException>());
        Assert.That(server.Requests, Has.Count.EqualTo(11));
    }

    [TestCase("made-up key")]
    [TestCase(null)]
    public void PasswordstateSendsItsHeadersToItsServerOnly(string apiKey)
    {
        using FakeHttpServer server = new();
        server.Answer("[]").Redirect("https://other.example.local/api/passwordlists/");
        using HttpClient client = PasswordstateInterface.CreateClient(apiKey, "123456", server);

        Assert.That(client.GetStringAsync("https://pass.example.local/api/passwordlists/").Result, Is.EqualTo("[]"));
        Assert.That(server.Requests[0].Headers["OTP"], Is.EqualTo("123456"));
        Assert.That(server.Requests[0].Headers.GetValueOrDefault("APIKey"), Is.EqualTo(apiKey));

        Assert.That(() => client.GetStringAsync("https://pass.example.local/api/passwordlists/"), Throws.TypeOf<RedirectRefusedException>());
        Assert.That(server.Requests, Has.Count.EqualTo(2));
    }

    // The form with the user name and password, and the one-time password in a header
    [TestCase(HttpStatusCode.TemporaryRedirect)]
    [TestCase(HttpStatusCode.Found)]
    public void SecretServerSendsThePasswordToItsServerOnly(HttpStatusCode status)
    {
        using FakeHttpServer server = new();
        server.Redirect("https://other.example.local/oauth2/token", status);
        using HttpClient client = SecretServerInterface.CreateClient(handler: server);
        OAuth2ServiceClient service = new("https://secrets.example.local/SecretServer", client);

        Assert.That(() => service.AuthorizeAsync(Grant_type.Password, "anna", "made-up password", null, "123456"),
            Throws.TypeOf<RedirectRefusedException>().With.Message.Contain("https://other.example.local"));

        Assert.That(server.Requests.Single().Headers["OTP"], Is.EqualTo("123456"));
        Assert.That(server.Requests.Single().Body, Does.Contain("made-up"));
    }

    [Test]
    public void TheTokenOfSecretServerFollowsARedirectWithinTheServer()
    {
        using FakeHttpServer server = new();
        server.Redirect("/new/api/secrets/1").Answer("{}").Redirect("https://other.example.local/");
        using HttpClient client = SecretServerInterface.CreateClient(token: "made-up token", handler: server);

        Assert.That(client.GetStringAsync("https://secrets.example.local/api/secrets/1").Result, Is.EqualTo("{}"));
        Assert.That(server.Requests.Select(request => request.Headers["Authorization"]), Is.All.EqualTo("Bearer made-up token"));
        Assert.That(() => client.GetStringAsync("https://secrets.example.local/api/secrets/1"), Throws.TypeOf<RedirectRefusedException>());
        Assert.That(server.Requests, Has.Count.EqualTo(3));
    }

    // With the handlers of the program and real connections: the default handler must not follow redirects by itself.
    [TestCase("vault")]
    [TestCase("key")]
    [TestCase("windows user")]
    [TestCase("secret server")]
    [TestCase("secret server, windows user")]
    public async Task TheSecondServerIsNotEvenConnectedTo(string connector)
    {
        using TcpListener first = new(IPAddress.Loopback, 0), second = new(IPAddress.Loopback, 0);
        first.Start();
        second.Start();
        string address = $"http://{first.LocalEndpoint}/", other = $"http://{second.LocalEndpoint}/";
        Task answer = RedirectOnce(first, other);
        Task<TcpClient> connected = second.AcceptTcpClientAsync();

        Assert.That(() => Send(connector, address), Throws.TypeOf<RedirectRefusedException>());

        await answer;
        Assert.That(connected.IsCompleted, Is.False);
    }

    private static async Task Send(string connector, string address)
    {
        if (connector == "vault")
        {
            using VaultOpenbaoClient vault = new(address, "made-up token");
            await vault.IsInitializedAsync();
            return;
        }

        using HttpClient client = connector switch
        {
            "secret server" => SecretServerInterface.CreateClient(token: "made-up token"),
            "secret server, windows user" => SecretServerInterface.CreateClient(windowsUser: true),
            _ => PasswordstateInterface.CreateClient(connector == "key" ? "made-up key" : null, "123456")
        };
        await client.GetStringAsync(address);
    }

    private static async Task RedirectOnce(TcpListener listener, string location)
    {
        using TcpClient client = await listener.AcceptTcpClientAsync();
        await using NetworkStream stream = client.GetStream();
        using StreamReader reader = new(stream);
        while (!string.IsNullOrEmpty(await reader.ReadLineAsync()))
        {
        }

        await using StreamWriter writer = new(stream);
        await writer.WriteAsync($"HTTP/1.1 307 Temporary Redirect\r\nLocation: {location}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
    }
}
