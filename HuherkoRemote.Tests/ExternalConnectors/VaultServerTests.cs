using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ExternalConnectors.CPS;
using ExternalConnectors.DSS;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Security;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>
/// Reads secrets from a server on this computer that answers like Passwordstate and Secret Server, through the same methods as
/// a connection does. The dialog for the address and the credentials is left out: its result is put in place by reflection.
/// </summary>
[NonParallelizable]
public class VaultServerTests
{
    private const string Password = "Zażółć \"gęślą\" & <jaźń> 🔑";
    private const string Token = "made-up-token";

    private static readonly RSA Key = RSA.Create(2048);
    private static readonly Type Passwordstate = ConnectionData(typeof(PasswordstateInterface), "CPSConnectionData");
    private static readonly Type SecretServer = ConnectionData(typeof(SecretServerInterface), "SSConnectionData");

    private Dictionary<FieldInfo, object> _before;

    [SetUp]
    public void SetUp() => _before = new[] { Passwordstate, SecretServer }.SelectMany(type => type.GetFields()).ToDictionary(field => field, field => field.GetValue(null));

    [TearDown]
    public void TearDown()
    {
        foreach ((FieldInfo field, object value) in _before) field.SetValue(null, value);
    }

    [Test]
    public void PasswordstateIsAskedWithTheApiKey()
    {
        using LocalWebServer server = PasswordstateServer(new { UserName = "anna", Password, Domain = "FIRMA" });
        SetPasswordstate(server, windowsUser: false);

        PasswordstateInterface.FetchSecretFromServer("42", out string user, out string password, out string domain, out string key);

        Assert.That((user, password, domain, key), Is.EqualTo(("anna", Password, "FIRMA", "")));
        LocalWebServer.Request request = server.Requests.Single();
        Assert.That(request.Path, Is.EqualTo("/api/passwords/42"));
        Assert.That(request.Headers["APIKey"], Is.EqualTo("made-up-key"));
        Assert.That(request.Headers["OTP"], Is.EqualTo("123456"));
    }

    [Test]
    public void PasswordstateIsAskedAsTheWindowsUserWithoutTheApiKey()
    {
        using LocalWebServer server = PasswordstateServer(new { UserName = "anna", Password });
        SetPasswordstate(server, windowsUser: true);

        PasswordstateInterface.FetchSecretFromServer("42", out _, out string password, out _, out _);

        Assert.That(password, Is.EqualTo(Password));
        Assert.That(server.Requests.Single().Path, Is.EqualTo("/winapi/passwords/42"));
        Assert.That(server.Requests.Single().Headers.Keys, Has.No.Member("APIKey"));
    }

    [Test]
    public void AKeyFromPasswordstateIsConvertedForPutty([Values(null, "made-up phrase")] string phrase, [Values] bool pkcs8)
    {
        using LocalWebServer server = PasswordstateServer(new { UserName = "anna", Password = "", GenericField1 = Pem(phrase, pkcs8), GenericField3 = phrase });
        SetPasswordstate(server, windowsUser: false);

        PasswordstateInterface.FetchSecretFromServer("42", out _, out _, out _, out string key);

        AssertPuttyKey(key);
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.NotFound)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public void ARefusalOfPasswordstateIsAnErrorWithoutTheKey(HttpStatusCode status)
    {
        using LocalWebServer server = new(_ => ((int)status, """[{ "errors": [{ "message": "no" }] }]"""));
        SetPasswordstate(server, windowsUser: false);

        Exception error = Assert.Catch(() => PasswordstateInterface.FetchSecretFromServer("42", out _, out _, out _, out _));

        Assert.That(error.ToString(), Does.Contain(((int)status).ToString()).And.Not.Contain("made-up-key"));
    }

    [Test]
    public void SecretServerGetsThePasswordOnceAndThenTheToken()
    {
        using LocalWebServer server = SecretServerWith(("Username", "anna"), ("Password", Password), ("Domain", "FIRMA"), ("Notes", "x"));
        SetSecretServer(server);

        for (int i = 0; i < 2; i++)
        {
            SecretServerInterface.FetchSecretFromServer("42", out string user, out string password, out string domain, out string key);
            Assert.That((user, password, domain, key), Is.EqualTo(("anna", Password, "FIRMA", "")));
        }

        Assert.That(server.Requests.Select(request => request.Path.Split('?')[0]), Is.EqualTo(new[] { "/oauth2/token", "/api/v1/secrets/42", "/api/v1/secrets/42" }));
        Assert.That(server.Requests[0].Body, Is.EqualTo("grant_type=password&username=user&password=made-up+password"));
        Assert.That(server.Requests[0].Headers["OTP"], Is.EqualTo("123456"));
        Assert.That(server.Requests.Skip(1).Select(request => request.Headers["Authorization"]), Is.All.EqualTo("Bearer " + Token));
    }

    [Test]
    public void SecretServerIsAskedAsTheWindowsUserWithoutAToken()
    {
        using LocalWebServer server = SecretServerWith(("Password", Password));
        SetSecretServer(server);
        Set(SecretServer, "ssSSO", true);

        SecretServerInterface.FetchSecretFromServer("42", out _, out string password, out _, out _);

        Assert.That(password, Is.EqualTo(Password));
        Assert.That(server.Requests.Single().Path, Does.StartWith("/winauthwebservices/api/v1/secrets/42"));
        Assert.That(server.Requests.Single().Headers.Keys, Has.No.Member("Authorization"));
    }

    // Without a one-time password, which the user would have to enter again.
    [Test]
    public void AnExpiredTokenIsRenewed([Values] bool refreshTokenWorks)
    {
        using LocalWebServer server = SecretServerWith([("Password", Password)], refreshTokenWorks);
        SetSecretServer(server);
        Set(SecretServer, "ssOTP", "");
        Set(SecretServer, "ssTokenBearer", "expired token");
        Set(SecretServer, "ssTokenRefresh", "made-up refresh");
        Set(SecretServer, "ssTokenExpiresOn", DateTime.UtcNow.AddMinutes(-1));

        SecretServerInterface.FetchSecretFromServer("42", out _, out string password, out _, out _);

        Assert.That(password, Is.EqualTo(Password));
        List<string> signIns = server.Requests.Where(request => request.Path == "/oauth2/token").Select(request => request.Body.Split('&')[0]).ToList();
        Assert.That(signIns, Is.EqualTo(refreshTokenWorks ? ["grant_type=refresh_token"] : new[] { "grant_type=refresh_token", "grant_type=password" }));
        Assert.That(server.Requests[^1].Headers["Authorization"], Is.EqualTo("Bearer " + Token));
    }

    [Test]
    public void AKeyFromSecretServerIsConvertedForPutty([Values(null, "made-up phrase")] string phrase, [Values] bool pkcs8)
    {
        string pem = Pem(phrase, pkcs8);
        using LocalWebServer server = SecretServerWith([("Private Key", "*** Not Valid For Display ***"), ("Private Key Passphrase", phrase ?? "")], keyFile: pem);
        SetSecretServer(server);

        SecretServerInterface.FetchSecretFromServer("42", out _, out _, out _, out string key);

        Assert.That(server.Requests[^1].Path, Does.StartWith("/api/v1/secrets/42/fields/private-key"));
        AssertPuttyKey(key);
    }

    [Test]
    public void ARefusalOfSecretServerIsAnErrorWithoutThePassword()
    {
        using LocalWebServer server = new(_ => (400, """{ "message": "Login failed." }"""));
        SetSecretServer(server);

        Exception error = Assert.Catch(() => SecretServerInterface.FetchSecretFromServer("42", out _, out _, out _, out _));

        Assert.That(error.ToString(), Does.Contain("400").And.Not.Contain("made-up"));
        Assert.That(server.Requests, Has.Count.EqualTo(1));
    }

    private static LocalWebServer PasswordstateServer(object secret) => new(_ => (200, JsonSerializer.Serialize(new[] { secret })));

    private static LocalWebServer SecretServerWith(params (string Name, string Value)[] fields) => SecretServerWith(fields, true);

    private static LocalWebServer SecretServerWith((string Name, string Value)[] fields, bool refreshTokenWorks = true, string keyFile = "") => new(request =>
    {
        if (request.Path == "/oauth2/token")
        {
            return !refreshTokenWorks && request.Body.StartsWith("grant_type=refresh_token", StringComparison.Ordinal)
                ? (400, """{ "message": "The refresh token is invalid." }""")
                : (200, JsonSerializer.Serialize(new { access_token = Token, token_type = "bearer", expires_in = 1200, refresh_token = "next" }));
        }

        return request.Path.Contains("/fields/")
            ? (200, keyFile)
            : (200, JsonSerializer.Serialize(new { id = 42, name = "sample", items = fields.Select(field => new { fieldName = field.Name, itemValue = field.Value }) }));
    });

    private static void SetPasswordstate(LocalWebServer server, bool windowsUser)
    {
        Set(Passwordstate, "ssUrl", server.Address);
        Set(Passwordstate, "ssPassword", "made-up-key");
        Set(Passwordstate, "ssOTP", "123456");
        Set(Passwordstate, "ssOTPTimeStampExpiration", DateTime.Now.AddMinutes(5));
        Set(Passwordstate, "ssSSO", windowsUser);
        Set(Passwordstate, "initdone", true);
    }

    private static void SetSecretServer(LocalWebServer server)
    {
        Set(SecretServer, "ssUrl", server.Address);
        Set(SecretServer, "ssUsername", "user");
        Set(SecretServer, "ssPassword", "made-up password");
        Set(SecretServer, "ssOTP", "123456");
        Set(SecretServer, "ssSSO", false);
        Set(SecretServer, "ssTokenBearer", "");
        Set(SecretServer, "initdone", true);
    }

    private static Type ConnectionData(Type connector, string name) =>
        connector.GetNestedType(name, BindingFlags.NonPublic) ?? throw new MissingMemberException(connector.Name, name);

    private static void Set(Type data, string field, object value) =>
        (data.GetField(field) ?? throw new MissingFieldException(data.Name, field)).SetValue(null, value);

    /// <summary>The key in PKCS#8 or the older format of OpenSSL, encrypted if there is a phrase.</summary>
    private static string Pem(string phrase, bool pkcs8)
    {
        if (pkcs8)
        {
            return phrase == null
                ? Key.ExportPkcs8PrivateKeyPem()
                : Key.ExportEncryptedPkcs8PrivateKeyPem(phrase, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 10_000));
        }

        using StringWriter text = new();
        using PemWriter writer = new(text);
        object privateKey = DotNetUtilities.GetRsaKeyPair(Key).Private;
        if (phrase == null) writer.WriteObject(privateKey);
        else writer.WriteObject(privateKey, "AES-256-CBC", phrase.ToCharArray(), new SecureRandom());
        writer.Writer.Flush();
        return text.ToString();
    }

    private static void AssertPuttyKey(string key)
    {
        string[] lines = key.Split('\n').Select(line => line.Trim()).ToArray();
        Assert.That(lines[0], Is.EqualTo("PuTTY-User-Key-File-2: ssh-rsa"));
        int start = Array.FindIndex(lines, line => line.StartsWith("Public-Lines:", StringComparison.Ordinal));
        byte[] publicKey = Convert.FromBase64String(string.Concat(lines.Skip(start + 1).Take(int.Parse(lines[start].Split(' ')[1]))));
        Assert.That(publicKey.AsSpan().IndexOf(Key.ExportParameters(false).Modulus), Is.Positive);
    }
}
