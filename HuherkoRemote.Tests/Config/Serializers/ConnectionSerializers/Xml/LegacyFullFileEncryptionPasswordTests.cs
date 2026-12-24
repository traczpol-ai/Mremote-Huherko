using System.Collections.Generic;
using System.Linq;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tests.Properties;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

// A file up to 2.5 that is encrypted whole has no XML to read until the password is right. Without
// it the load ends like the load of a later format: with nothing, and with the open file untouched.
[NonParallelizable]
public class LegacyFullFileEncryptionPasswordTests
{
    private const string CorrectPassword = "Password";
    // Has to fail the padding check of this fixture, which about 1 in 256 passwords does not.
    private const string WrongPassword = "notThePassword";

    private bool _wasLoaded;
    private int _prompts;

    [SetUp]
    public void Setup()
    {
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        Runtime.ConnectionsService.IsConnectionsFileLoaded = true;
        _prompts = 0;
    }

    [TearDown]
    public void Teardown()
    {
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
    }

    [Test]
    public void ACancelledPromptLoadsNothing()
    {
        AssertLoadsNothing(Deserializer());

        Assert.That(_prompts, Is.EqualTo(1));
    }

    [Test]
    public void AnEmptyPasswordLoadsNothing()
    {
        AssertLoadsNothing(Deserializer(""));

        Assert.That(_prompts, Is.EqualTo(1));
    }

    [Test]
    public void AWrongPasswordLoadsNothing()
    {
        AssertLoadsNothing(Deserializer(WrongPassword, WrongPassword, WrongPassword));

        Assert.That(_prompts, Is.EqualTo(3));
    }

    [Test]
    public void WithNobodyToAskNothingIsLoaded()
    {
        AssertLoadsNothing(new XmlConnectionsDeserializer());
    }

    [Test]
    public void TheCorrectPasswordAfterAWrongOneLoadsTheFile()
    {
        ConnectionTreeModel loaded = Deserializer(WrongPassword, CorrectPassword)
            .Deserialize(Properties.Resources.confCons_v2_5_passwordis_Password_fullencryption);

        Assert.That(loaded.RootNodes.Single().Children, Has.Count.EqualTo(3));
        Assert.That(_prompts, Is.EqualTo(2));
    }

    private static void AssertLoadsNothing(XmlConnectionsDeserializer deserializer)
    {
        ConnectionTreeModel loaded = deserializer.Deserialize(Properties.Resources.confCons_v2_5_passwordis_Password_fullencryption);

        Assert.That(loaded, Is.Null);
        Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.True);
    }

    // Answers the prompts in turn; once out of answers, the prompt is cancelled.
    private XmlConnectionsDeserializer Deserializer(params string[] answers)
    {
        Queue<string> remaining = new(answers);
        return new XmlConnectionsDeserializer(() =>
        {
            _prompts++;
            return remaining.Count > 0
                ? new Optional<SecureString>(remaining.Dequeue().ConvertToSecureString())
                : Optional<SecureString>.Empty;
        });
    }
}
