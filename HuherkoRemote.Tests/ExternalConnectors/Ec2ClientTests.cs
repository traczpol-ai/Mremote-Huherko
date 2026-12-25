using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using ExternalConnectors.AWS;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>The EC2 lookup against made-up answers in the format of the Query API, and the examples of AWS for its signature.</summary>
public class Ec2ClientTests
{
    // The key pair, the time and the results are published by AWS as examples and give no access to anything.
    private const string KeyId = "AKIDEXAMPLE";
    private const string Key = "wJalrXUtnFEMI/K7MDENG+bPxRfiCYEXAMPLEKEY";
    private static readonly DateTimeOffset Time = new(2015, 8, 30, 12, 36, 0, TimeSpan.Zero);

    private readonly List<TimeSpan> _delays = [];
    private FakeHttpServer _server;

    [SetUp]
    public void Setup()
    {
        _delays.Clear();
        _server = new FakeHttpServer();
    }

    [TearDown]
    public void Teardown() => _server.Dispose();

    [Test]
    public void TheSignatureMatchesTheExamplesOfAws()
    {
        Dictionary<string, string> headers = new() { ["Host"] = "example.amazonaws.com", ["X-Amz-Date"] = "20150830T123600Z" };
        Assert.That(Sign("POST", "https://example.amazonaws.com/", headers, "", "service"), Is.EqualTo(
            "AWS4-HMAC-SHA256 Credential=AKIDEXAMPLE/20150830/us-east-1/service/aws4_request, SignedHeaders=host;x-amz-date, " +
            "Signature=5da7c1a2acd57cee7505fc6676e4e544621c30862966e37dddb68e92efbe5d6b"));

        headers["Content-Type"] = "application/x-www-form-urlencoded";
        Assert.That(Sign("POST", "https://example.amazonaws.com/", headers, "Param1=value1", "service"),
            Does.EndWith("SignedHeaders=content-type;host;x-amz-date, Signature=ff11897932ad3f4e8b18135d722051e5ac45fc38421b1da7b9d196a0fe09473a"));

        headers["Content-Type"] = "application/x-www-form-urlencoded; charset=utf-8";
        headers["Host"] = "iam.amazonaws.com";
        Assert.That(Sign("GET", "https://iam.amazonaws.com/?Version=2010-05-08&Action=ListUsers", headers, "", "iam"),
            Does.EndWith("Signature=5d672d79c15b13162d9279b0855cfba6789a8edb4c82c400e06b5924a6f2b5d7"));
    }

    [Test]
    public async Task TheFieldsOfTheInstancesAreRead()
    {
        _server.Answer(Page(
            Instance("i-1", 16, "<ipAddress>203.0.113.7</ipAddress><privateIpAddress>10.0.0.7</privateIpAddress>",
                "<item><key>Owner</key><value>x</value></item><item><key>Name</key><value>web &amp; mail</value></item>") +
            Instance("i-2", 80, "<privateIpAddress>10.0.0.8</privateIpAddress>")));
        using Ec2Client client = Client();

        List<InstanceInfo> instances = await client.DescribeInstancesAsync();

        Assert.That(instances.Select(i => (i.InstanceId, i.Name, i.Status, i.PublicIP, i.PrivateIP)), Is.EqualTo(new[]
        {
            ("i-1", "web & mail", "Running", "203.0.113.7", "10.0.0.7"),
            ("i-2", "", "Stopped", "", "10.0.0.8")
        }));
    }

    [Test]
    public async Task TheRequestIsSignedAndDoesNotContainTheKey()
    {
        _server.Answer(Page(""));
        using Ec2Client client = Client();

        Assert.That(await client.DescribeInstancesAsync(), Is.Empty);

        FakeHttpServer.Request request = _server.Requests.Single();
        Assert.That((request.Method, request.Url, request.Body),
            Is.EqualTo(("POST", "https://ec2.eu-central-1.amazonaws.com/", "Action=DescribeInstances&Version=2016-11-15")));
        Dictionary<string, string> signed = new()
        {
            ["content-type"] = request.Headers["Content-Type"], ["host"] = "ec2.eu-central-1.amazonaws.com", ["x-amz-date"] = request.Headers["X-Amz-Date"]
        };
        Assert.That(request.Headers["Authorization"], Is.EqualTo(AwsSignature.CreateAuthorization(
            "POST", new Uri(request.Url), signed, Encoding.UTF8.GetBytes(request.Body), KeyId, Key, "eu-central-1", "ec2", Time)));
        Assert.That(string.Concat(request.Headers.Values), Does.Not.Contain(Key));
    }

    [Test]
    public async Task AllPagesAreRead()
    {
        _server.Answer(Page(Instance("i-1", 16), "a+b/c=")).Answer(Page(Instance("i-2", 16), "second")).Answer(Page(Instance("i-3", 16)));
        using Ec2Client client = Client();

        Assert.That((await client.DescribeInstancesAsync()).Select(i => i.InstanceId), Is.EqualTo(new[] { "i-1", "i-2", "i-3" }));
        Assert.That(_server.Requests.Select(request => request.Body.Split("2016-11-15")[1]),
            Is.EqualTo(new[] { "", "&NextToken=a%2Bb%2Fc%3D", "&NextToken=second" }));
    }

    [Test]
    public async Task APageThatRefersToAnEarlierOneEndsTheLookup()
    {
        _server.Answer(Page(Instance("i-1", 16), "a")).Answer(Page(Instance("i-2", 16), "b")).Answer(Page(Instance("i-3", 16), "a"));
        using Ec2Client client = Client();

        Assert.That((await Assert.ThrowsAsync<Ec2Exception>(client.DescribeInstancesAsync))!.Message, Does.Contain("already read"));
        Assert.That(_server.Requests, Has.Count.EqualTo(3));
    }

    [TestCase("eu-central-1", "ec2.eu-central-1.amazonaws.com")]
    [TestCase("us-gov-west-1", "ec2.us-gov-west-1.amazonaws.com")]
    [TestCase("cn-north-1", "ec2.cn-north-1.amazonaws.com.cn")]
    [TestCase("cn-northwest-1", "ec2.cn-northwest-1.amazonaws.com.cn")]
    public void TheEndpointFollowsThePartition(string region, string host) =>
        Assert.That(Ec2Client.GetEndpoint(region).AbsoluteUri, Is.EqualTo($"https://{host}/"));

    [TestCase("")]
    [TestCase("EU Central")]
    [TestCase("eu-central-1.example.com/")]
    public void ARegionThatIsNotANameIsRefused(string region) =>
        Assert.That(() => Ec2Client.GetEndpoint(region), Throws.ArgumentException);

    [TestCase("", "x")]
    [TestCase("x", "")]
    public void MissingKeysAreReportedWithoutARequest(string keyId, string key) =>
        Assert.That(() => new Ec2Client(keyId, key, "eu-central-1", _server), Throws.ArgumentException);

    [Test]
    public async Task AnErrorOfAwsKeepsItsMessageAndIsNotRepeated()
    {
        _server.Answer(Error("UnauthorizedOperation", "You are not authorized to perform this operation."), HttpStatusCode.Forbidden);
        using Ec2Client client = Client();

        Ec2Exception error = await Assert.ThrowsAsync<Ec2Exception>(client.DescribeInstancesAsync);

        Assert.That((error!.Message, error.ErrorCode, error.RequestId, error.StatusCode),
            Is.EqualTo(("You are not authorized to perform this operation.", "UnauthorizedOperation", "request-1", HttpStatusCode.Forbidden)));
        Assert.That(_server.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ThrottlingAndFailedConnectionsAreRepeatedAfterAWait()
    {
        _server.Answer(Error("RequestLimitExceeded", "Request limit exceeded."), HttpStatusCode.ServiceUnavailable)
            .Fail(new HttpRequestException("made-up failure")).Answer(Page(Instance("i-1", 16)));
        using Ec2Client client = Client();

        Assert.That(await client.DescribeInstancesAsync(), Has.Count.EqualTo(1));
        Assert.That(_delays, Has.Count.EqualTo(2));
        Assert.That(_delays[0], Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
        Assert.That(_delays[1], Is.LessThanOrEqualTo(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void AfterThreeAttemptsTheErrorIsReported()
    {
        for (int i = 0; i < 3; i++) _server.Answer("<html><body>busy</body></html>", HttpStatusCode.BadGateway);
        using Ec2Client client = Client();

        Assert.That(client.DescribeInstancesAsync, Throws.TypeOf<Ec2Exception>().With.Message.EqualTo("AWS error (HTTP 502 Bad Gateway)"));
        Assert.That(_server.Requests, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task AWrongClockIsCorrectedWithTheTimeOfAws()
    {
        _server.Answer(Error("RequestExpired", "Request has expired."), HttpStatusCode.BadRequest, Time.AddHours(2)).Answer(Page(""));
        using Ec2Client client = Client();

        await client.DescribeInstancesAsync();

        Assert.That(_server.Requests.Select(request => request.Headers["X-Amz-Date"]), Is.EqualTo(new[] { "20150830T123600Z", "20150830T143600Z" }));
        Assert.That(_delays, Is.Empty);
    }

    [Test]
    public void AnAnswerWithADtdIsRefused()
    {
        _server.Answer("""<!DOCTYPE x [<!ENTITY a "b">]><DescribeInstancesResponse>&a;</DescribeInstancesResponse>""");
        using Ec2Client client = Client();

        Assert.That(client.DescribeInstancesAsync, Throws.TypeOf<Ec2Exception>().With.Message.EqualTo("The answer of AWS is not valid XML."));
    }

    private Ec2Client Client() => new(KeyId, Key, "eu-central-1", _server, new FixedClock(), delay =>
    {
        _delays.Add(delay);
        return Task.CompletedTask;
    });

    private static string Sign(string method, string url, Dictionary<string, string> headers, string body, string service) =>
        AwsSignature.CreateAuthorization(method, new Uri(url), headers, Encoding.UTF8.GetBytes(body), KeyId, Key, "us-east-1", service, Time);

    private static string Page(string reservations, string nextToken = null) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><DescribeInstancesResponse xmlns="http://ec2.amazonaws.com/doc/2016-11-15/"><requestId>request-1</requestId><reservationSet>{reservations}</reservationSet>{(nextToken == null ? "" : $"<nextToken>{nextToken}</nextToken>")}</DescribeInstancesResponse>""";

    // The address of the network interface has the same element names as the one of the instance.
    private static string Instance(string id, int state, string addresses = "", string tags = null) =>
        $"<item><reservationId>r-{id}</reservationId><groupSet/><instancesSet><item><instanceId>{id}</instanceId><instanceState><code>{state}</code><name>x</name></instanceState>" +
        "<networkInterfaceSet><item><privateIpAddress>10.9.9.9</privateIpAddress></item></networkInterfaceSet>" +
        $"{addresses}{(tags == null ? "" : $"<tagSet>{tags}</tagSet>")}</item></instancesSet></item>";

    private static string Error(string code, string message) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Response><Errors><Error><Code>{code}</Code><Message>{message}</Message></Error></Errors><RequestID>request-1</RequestID></Response>""";

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Time;
    }
}
