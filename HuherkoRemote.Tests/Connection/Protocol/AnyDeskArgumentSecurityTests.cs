using System.Reflection;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol.AnyDesk;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

/// <summary>
/// The AnyDesk ID comes from the connections file and must not be read by AnyDesk as an option.
/// A probe stands in for AnyDesk.exe. Close() is not called on purpose: it could close a real AnyDesk.
/// </summary>
public class AnyDeskArgumentSecurityTests
{
    private const string Password = "pr06-synthetic-secret";
    private ArgvProbe _probe;

    [OneTimeSetUp]
    public void CreateProbe() => _probe = ArgvProbe.Create();

    [OneTimeTearDown]
    public void DeleteProbe() => _probe?.Dispose();

    [SetUp]
    public void Reset() => _probe.Reset();

    [TestCase("--set-password")]
    [TestCase("--remove-password")]
    [TestCase("--remove")]
    [TestCase("--stop-service")]
    [TestCase("-x")]
    public void OptionInTheIdIsRefusedAndNothingIsStarted(string id)
    {
        bool started = Start(id);

        Assert.That(_probe.WasStarted(3_000), Is.False, "AnyDesk was started with an option taken from the ID");
        Assert.That(started, Is.False);
    }

    [TestCase("123456789")]
    [TestCase("my-alias@ad")]
    public void OrdinaryIdArrivesAsOneArgumentAndThePasswordOnlyOnStandardInput(string id)
    {
        Start(id);

        Assert.That(_probe.ReadArguments(), Is.EqualTo(new[] { id, "--with-password", "--plain" }));
        Assert.That(_probe.ReadInput().TrimEnd('\r', '\n'), Is.EqualTo(Password));
    }

    private bool Start(string id)
    {
        ProtocolAnyDesk protocol = new(new ConnectionInfo { Hostname = id, Password = Password });
        MethodInfo start = typeof(ProtocolAnyDesk).GetMethod("StartAnydeskConnection", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(start, Is.Not.Null, "ProtocolAnyDesk.StartAnydeskConnection was not found");
        return (bool)start.Invoke(protocol, new object[] { _probe.Path });
    }
}
