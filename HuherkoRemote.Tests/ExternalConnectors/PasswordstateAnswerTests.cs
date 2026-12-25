using System;
using ExternalConnectors.CPS;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

public class PasswordstateAnswerTests
{
    [Test]
    public void TheFirstSecretOfTheListIsRead()
    {
        Assert.That(PasswordstateInterface.ReadFirstSecret("""[{ "UserName": "anna" }, { "UserName": "jan" }]""")!["UserName"]!.ToString(),
                    Is.EqualTo("anna"));
    }

    [TestCase("[]")]
    [TestCase("null")]
    public void NoSecretIsNotAnError(string json) => Assert.That(PasswordstateInterface.ReadFirstSecret(json), Is.Null);

    [TestCase("")]
    [TestCase("<html>made-up-secret</html>")]
    [TestCase("""{ "Password": "made-up-secret" }""")]
    [TestCase("""["made-up-secret"]""")]
    [TestCase("[null]")]
    [TestCase("1")]
    public void AnotherAnswerIsRefusedWithoutShowingIt(string json)
    {
        FormatException error = Assert.Throws<FormatException>(() => PasswordstateInterface.ReadFirstSecret(json));
        Assert.That(error!.ToString(), Does.Not.Contain("made-up-secret"));
    }
}
