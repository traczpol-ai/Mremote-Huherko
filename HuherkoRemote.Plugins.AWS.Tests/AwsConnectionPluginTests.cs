using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ExternalConnectors.AWS;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Tests.TestHelpers;
using NSubstitute;
using NUnit.Framework;
using ConnectionData = ExternalConnectors.AWS.EC2FetchDataService.AWSConnectionData;

namespace HuherkoRemote.Plugins.AWS.Tests;

/// <summary>The lookup of an instance in the region of the connection, against made-up answers instead of AWS.</summary>
[NonParallelizable]
public class AwsConnectionPluginTests
{
    private const string Instance = "i-1";
    private const string RegionKey = "mRp.AWS.EC2Region";

    private readonly TestClock _clock = new();
    private FakeHttpServer _aws;
    private Ec2InstanceCache _cache;
    private Func<string> _configuredDefault;
    private IMessageWriter _messages;
    private AwsConnectionPlugin _plugin;

    [SetUp]
    public void Setup()
    {
        _aws = new FakeHttpServer();
        _cache = EC2FetchDataService.Instances;
        _configuredDefault = AwsRegions.ConfiguredDefault;
        EC2FetchDataService.Instances = new Ec2InstanceCache(
            (keyId, secret, region) => new Ec2Client(keyId, secret, region, new Shared(_aws), delay: _ => Task.CompletedTask), _clock);
        AwsRegions.ConfiguredDefault = null;
        // With a key set, the window that asks for one is not shown.
        (ConnectionData.awsKeyID, ConnectionData.awsKey) = ("AKIDEXAMPLE", "made-up-key");

        _messages = Substitute.For<IMessageWriter>();
        IPluginResources resources = Substitute.For<IPluginResources>();
        resources.GetString(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        IPluginContext context = Substitute.For<IPluginContext>();
        context.Messages.Returns(_messages);
        context.Resources.Returns(resources);
        _plugin = new AwsConnectionPlugin();
        _plugin.Initialize(context);
    }

    [TearDown]
    public void Teardown()
    {
        EC2FetchDataService.Instances = _cache;
        AwsRegions.ConfiguredDefault = _configuredDefault;
        AwsRegions.ConfiguredCustom = null;
        (ConnectionData.awsKeyID, ConnectionData.awsKey) = ("", "");
        _aws.Dispose();
    }

    [TestCase("us-east-1", "eu-west-1", "us-east-1")]
    [TestCase(" US-East-1 ", null, "us-east-1")]
    [TestCase("xx-newplace-1", null, "xx-newplace-1")] // a region that is not in the list
    [TestCase("", "eu-west-1", "eu-west-1")]
    [TestCase(null, "eu-west-1", "eu-west-1")]
    [TestCase("", "", "eu-central-1")]
    [TestCase("", null, "eu-central-1")]
    public async Task TheRegionOfTheConnectionComesBeforeTheDefaultOne(string region, string configured, string expected)
    {
        if (configured != null) AwsRegions.ConfiguredDefault = () => configured;
        _aws.Answer(Found("203.0.113.7"));
        IPluginConnection connection = Connection(region);

        Assert.That(_plugin.CanResolve(connection), Is.True);
        await _plugin.ResolveAsync(connection, CancellationToken.None);

        Assert.That(connection.Hostname, Is.EqualTo("203.0.113.7"));
        Assert.That(_aws.Requests.Single().Url, Is.EqualTo($"https://ec2.{expected}.amazonaws.com/"));
        Assert.That(_aws.Requests.Single().Headers["Authorization"], Does.Contain($"/{expected}/ec2/"));
    }

    [Test]
    public async Task TheAnswersOfEachRegionAndKeyAreKeptApartForAMinute()
    {
        _aws.Answer(Found("203.0.113.1")).Answer(Found("203.0.113.2")).Answer(Found("203.0.113.3")).Answer(Found("203.0.113.4"));

        Assert.That(await Resolve("eu-central-1"), Is.EqualTo("203.0.113.1"));
        Assert.That(await Resolve("us-east-1"), Is.EqualTo("203.0.113.2"));
        Assert.That(await Resolve("eu-central-1"), Is.EqualTo("203.0.113.1"), "from the memory");
        Assert.That(await Resolve("us-east-1"), Is.EqualTo("203.0.113.2"), "from the memory");

        ConnectionData.awsKeyID = "AKIDOTHER";
        Assert.That(await Resolve("eu-central-1"), Is.EqualTo("203.0.113.3"), "another key");

        ConnectionData.awsKeyID = "AKIDEXAMPLE";
        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.That(await Resolve("eu-central-1"), Is.EqualTo("203.0.113.4"), "after a minute");
        Assert.That(_aws.Requests, Has.Count.EqualTo(4));
    }

    // AWS gives the same answer for a wrong key and for a region that the account did not enable.
    [TestCase("AuthFailure", HttpStatusCode.Unauthorized)]
    [TestCase("OptInRequired", HttpStatusCode.Forbidden)]
    public async Task ARegionThatIsNotEnabledIsExplained(string code, HttpStatusCode status)
    {
        _aws.Answer($"<Response><Errors><Error><Code>{code}</Code><Message>Not validated.</Message></Error></Errors></Response>", status);
        IPluginConnection connection = Connection("ap-east-1");

        ConnectionAddressException error = await Assert.ThrowsAsync<ConnectionAddressException>(() => _plugin.ResolveAsync(connection, CancellationToken.None));

        Assert.That(error!.Message, Does.Contain("ap-east-1").And.Contain("not be enabled for the account").And.Contain("Not validated."));
        Assert.That(connection.Hostname, Is.EqualTo("saved.example"));
    }

    [Test]
    public async Task ACodeThatIsNoneIsRefusedWithoutARequest()
    {
        ConnectionAddressException error = await Assert.ThrowsAsync<ConnectionAddressException>(
            () => _plugin.ResolveAsync(Connection("example.com/"), CancellationToken.None));

        Assert.That(error!.Message, Does.Contain("example.com/"));
        Assert.That(_aws.Requests, Is.Empty);
    }

    [Test]
    public async Task AnUnknownServerPointsToTheRegion()
    {
        for (int attempt = 0; attempt < 3; attempt++)
            _aws.Fail(new HttpRequestException(HttpRequestError.NameResolutionError, "no such host"));

        ConnectionAddressException error = await Assert.ThrowsAsync<ConnectionAddressException>(
            () => _plugin.ResolveAsync(Connection("eu-nowhere-9"), CancellationToken.None));

        Assert.That(error!.Message, Does.Contain("eu-nowhere-9"));
    }

    [Test]
    public async Task AnInstanceThatIsNotInTheRegionIsReportedAndTheSavedAddressStays()
    {
        _aws.Answer(Found("203.0.113.7", "i-other"));

        Assert.That(await Resolve("us-east-1"), Is.EqualTo("saved.example"));

        _messages.Received(1).Warning(Arg.Is<string>(text => text.Contains(Instance) && text.Contains("us-east-1")));
    }

    [Test]
    public void TheRegionIsOfferedAsAList()
    {
        AwsRegions.ConfiguredDefault = () => "eu-west-1";
        IReadOnlyList<PluginPropertyChoice> choices = Choices();

        Assert.That(choices[0], Is.EqualTo(new PluginPropertyChoice("", "Default: eu-west-1 – Europe (Ireland)")));
        Assert.That(choices, Does.Contain(new PluginPropertyChoice("eu-central-1", "eu-central-1 – Europe (Frankfurt)")));

        AwsRegions.ConfiguredDefault = () => "us-east-1";
        Assert.That(Choices()[0].Text, Does.Contain("us-east-1"), "after the default was changed");
    }

    [Test]
    public void TheRegionsOfTheUserAreOnTheListUntilTheyAreRemoved()
    {
        AwsRegions.ConfiguredCustom = () => "xx-newplace-1=New place;xx-newplace-2";
        Assert.That(Choices().TakeLast(2), Is.EqualTo(new[]
        {
            new PluginPropertyChoice("xx-newplace-1", "xx-newplace-1 – New place"), new PluginPropertyChoice("xx-newplace-2", "xx-newplace-2")
        }));

        AwsRegions.ConfiguredCustom = () => "";
        Assert.That(Choices().Select(choice => choice.Value), Has.None.StartWith("xx-"));
    }

    private IReadOnlyList<PluginPropertyChoice> Choices() => _plugin.ConnectionProperties.Single(property => property.Key == RegionKey).Choices;

    private async Task<string> Resolve(string region)
    {
        IPluginConnection connection = Connection(region);
        await _plugin.ResolveAsync(connection, CancellationToken.None);
        return connection.Hostname;
    }

    private static IPluginConnection Connection(string region)
    {
        Dictionary<string, string> properties = new() { ["mRp.AWS.Enabled"] = "True", ["mRp.AWS.EC2InstanceId"] = Instance };
        if (region != null) properties[RegionKey] = region;
        IPluginConnection connection = Substitute.For<IPluginConnection>();
        connection.Hostname = "saved.example";
        connection.GetPluginProperty(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => properties.GetValueOrDefault(call.ArgAt<string>(0), call.ArgAt<string>(1)));
        return connection;
    }

    private static string Found(string address, string id = Instance) =>
        "<DescribeInstancesResponse><reservationSet><item><instancesSet><item>" +
        $"<instanceId>{id}</instanceId><ipAddress>{address}</ipAddress></item></instancesSet></item></reservationSet></DescribeInstancesResponse>";

    /// <summary>Every client disposes of its handler, but the server is there for all of them.</summary>
    private sealed class Shared(HttpMessageHandler server) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _server = new(server, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _server.SendAsync(request, cancellationToken);
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
