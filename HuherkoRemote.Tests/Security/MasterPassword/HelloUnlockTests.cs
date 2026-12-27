using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Security.MasterPassword;

public class HelloUnlockTests
{
    private const string Password = "Główne hasło";
    private static readonly ConnectionListIdentity List = ConnectionListIdentity.ForFile(@"C:\made-up\confCons.xml");
    private static readonly ConnectionListIdentity Other = ConnectionListIdentity.ForFile(@"C:\made-up\other.xml");

    private string _file;
    private FakeWindowsHello _hello;
    private HelloUnlock _unlock;

    [SetUp]
    public void SetUp()
    {
        _file = Path.Combine(Path.GetTempPath(), $"huherko-hello-{Guid.NewGuid():N}.json");
        _hello = new FakeWindowsHello();
        _unlock = new HelloUnlock(_hello, _file);
    }

    [TearDown]
    public void TearDown() => File.Delete(_file);

    [Test]
    public void TheMasterPasswordComesBackOnlyThroughTheKey()
    {
        Assert.That(_unlock.Enroll(List, Password.ConvertToSecureString()), Is.True);
        int checks = _hello.Checks;

        // After the next start of the program.
        string unlocked = new HelloUnlock(_hello, _file).Unlock(List)?.ConvertToUnsecureString();

        Assert.That(unlocked, Is.EqualTo(Password));
        Assert.That(_hello.Checks, Is.EqualTo(checks + 1));
        Assert.That((_unlock.Has(List), _unlock.Has(Other)), Is.EqualTo((true, false)));
        Assert.That(_unlock.Unlock(Other), Is.Null);
    }

    // Neither the file nor DPAPI alone is enough: without the signature the content stays encrypted.
    [Test]
    public void TheFileDoesNotContainTheMasterPassword()
    {
        _unlock.Enroll(List, Password.ConvertToSecureString());

        string text = File.ReadAllText(_file);
        string entry = (string)JsonNode.Parse(text)!.AsObject().Single().Value;
        byte[] content = ProtectedData.Unprotect(Convert.FromBase64String(entry), Encoding.UTF8.GetBytes("HuherkoRemote master password 1"), DataProtectionScope.CurrentUser);

        Assert.That(text, Does.Not.Contain(Password).And.Not.Contain("made-up"));
        Assert.That(content.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Password)), Is.Negative);
        Assert.That(content.AsSpan().IndexOf(Encoding.Unicode.GetBytes(Password)), Is.Negative);
    }

    [Test]
    public void ARefusalKeepsTheEntry()
    {
        _unlock.Enroll(List, Password.ConvertToSecureString());
        _hello.IsRefused = true;

        Assert.That(_unlock.Unlock(List), Is.Null);

        _hello.IsRefused = false;
        Assert.That(_unlock.Unlock(List)?.ConvertToUnsecureString(), Is.EqualTo(Password));
    }

    [Test]
    public void AResetOfWindowsHelloRemovesTheEntry([Values] bool hasNewKey)
    {
        _unlock.Enroll(List, Password.ConvertToSecureString());
        _hello.Key = hasNewKey ? RandomNumberGenerator.GetBytes(32) : null;

        Assert.That(_unlock.Unlock(List), Is.Null);
        Assert.That(_unlock.Has(List), Is.False);
    }

    [Test]
    public void AnEntryOfAnotherListIsNotAccepted()
    {
        _unlock.Enroll(List, Password.ConvertToSecureString());
        _unlock.Enroll(Other, "other".ConvertToSecureString());
        JsonObject entries = JsonNode.Parse(File.ReadAllText(_file))!.AsObject();
        string[] names = entries.Select(entry => entry.Key).ToArray();
        string[] values = entries.Select(entry => (string)entry.Value).ToArray();
        File.WriteAllText(_file, new JsonObject { [names[0]] = values[1], [names[1]] = values[0] }.ToJsonString());

        Assert.That(_unlock.Unlock(List), Is.Null);
        Assert.That(_unlock.Unlock(Other), Is.Null);
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("null")]
    [TestCase("[1]")]
    public void ADamagedFileCountsAsEmpty(string content)
    {
        File.WriteAllText(_file, content);

        Assert.That(_unlock.Has(List), Is.False);
        Assert.That(_unlock.Unlock(List), Is.Null);
        Assert.That(_unlock.Enroll(List, Password.ConvertToSecureString()), Is.True);
        Assert.That(_unlock.Unlock(List)?.ConvertToUnsecureString(), Is.EqualTo(Password));
    }

    [Test]
    public void ForgettingRemovesOneOrAll()
    {
        _unlock.Enroll(List, Password.ConvertToSecureString());
        _unlock.Enroll(Other, "other".ConvertToSecureString());

        _unlock.Forget(List);
        Assert.That((_unlock.Has(List), _unlock.Has(Other)), Is.EqualTo((false, true)));

        _unlock.ForgetAll();
        Assert.That(File.Exists(_file), Is.False);
    }
}
