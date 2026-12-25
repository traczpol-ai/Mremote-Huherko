using System;
using System.Collections.Generic;
using ExternalConnectors;
using HuherkoRemote.App;
using Microsoft.Win32;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

[NonParallelizable]
public class ServerAddressTests
{
    private readonly string _path = @"Software\HuherkoRemoteTest\Address-" + Guid.NewGuid().ToString("N");
    private readonly List<string> _questions = [];
    private Func<string, bool> _confirm;
    private Func<string, string, string> _redirectText;
    private Func<string, bool> _askUser;
    private RegistryKey _key;
    private bool _answer;

    [SetUp]
    public void Setup()
    {
        (_confirm, _redirectText, _askUser) = (ServerAddress.ConfirmUnencrypted, ServerAddress.RedirectRefusedText, ConnectorQuestions.AskUser);
        _questions.Clear();
        ConnectorQuestions.AskUser = question =>
        {
            _questions.Add(question);
            return _answer;
        };
        ConnectorQuestions.Register();
        _key = Registry.CurrentUser.CreateSubKey(_path);
    }

    [TearDown]
    public void Teardown()
    {
        (ServerAddress.ConfirmUnencrypted, ServerAddress.RedirectRefusedText, ConnectorQuestions.AskUser) = (_confirm, _redirectText, _askUser);
        _key.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, false);
    }

    [TestCase("https://vault.example.local:8200")]
    [TestCase("http://localhost:8200")]
    [TestCase("http://127.0.0.1:8200")]
    [TestCase("http://[::1]:8200")]
    [TestCase("not an address")]
    [TestCase("")]
    public void AnAddressThatSendsNothingUnencryptedOverTheNetworkIsNotAskedAbout(string url)
    {
        Assert.That(ServerAddress.IsAllowed(url, _key), Is.True);
        Assert.That(_questions, Is.Empty);
    }

    [Test]
    public void AnUnencryptedServerIsAskedAboutUntilItIsAllowed()
    {
        _answer = false;
        Assert.That(ServerAddress.IsAllowed("http://vault.example.local:8200/ui", _key), Is.False);
        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(_questions[0], Does.Contain("http://vault.example.local:8200").And.Not.Contain("/ui"));

        _answer = true;
        Assert.That(ServerAddress.IsAllowed("http://vault.example.local:8200/ui", _key), Is.True);
        Assert.That(ServerAddress.IsAllowed(" HTTP://VAULT.example.local:8200", _key), Is.True);
        Assert.That(_questions, Has.Count.EqualTo(2));

        _answer = false;
        Assert.That(ServerAddress.IsAllowed("http://vault.example.local:8201", _key), Is.False);
        Assert.That(ServerAddress.IsAllowed("http://other.example.local:8200", _key), Is.False);
    }

    [Test]
    public void TheTextAboutARedirectNamesBothServers() =>
        Assert.That(ServerAddress.RedirectRefusedText("https://a.example.local", "https://b.example.local"),
            Does.Contain("https://a.example.local").And.Contain("https://b.example.local"));
}
