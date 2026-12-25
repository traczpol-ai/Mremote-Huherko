using System;
using System.Threading;
using ExternalConnectors;
using ExternalConnectors.AWS;
using Microsoft.Win32;
using NUnit.Framework;
using AWSConnectionData = ExternalConnectors.AWS.EC2FetchDataService.AWSConnectionData;

namespace HuherkoRemote.Tests.ExternalConnectors;

/// <summary>The secret key of AWS is encrypted for the Windows user, also if an earlier version stored it as plain text.</summary>
public class AwsStoredKeyTests
{
    private const string KeyId = "AKIAIOSFODNN7EXAMPLE", Secret = "made-up/secret+key=ą";

    private readonly string _root = @"Software\HuherkoRemoteTest\Aws-" + Guid.NewGuid().ToString("N");

    private string New => _root + @"\new";
    private string Old => _root + @"\old";

    [TearDown]
    public void Teardown() => Registry.CurrentUser.DeleteSubKeyTree(_root, false);

    [Test]
    public void TheSecretIsStoredEncryptedAndReadAgain()
    {
        using RegistryKey key = Open();

        AWSConnectionData.Save(key, KeyId, Secret);

        AssertEncrypted(key);
        Assert.That(AWSConnectionData.Load(key), Is.EqualTo((KeyId, Secret)));
    }

    [Test]
    public void ReadingReplacesThePlainTextOfAnEarlierVersion()
    {
        using RegistryKey key = Open();
        StorePlainText(key);

        Assert.That(AWSConnectionData.Load(key), Is.EqualTo((KeyId, Secret)));
        AssertEncrypted(key);
        Assert.That(AWSConnectionData.Load(key), Is.EqualTo((KeyId, Secret)));
    }

    [Test]
    public void ThePlainTextIsReplacedAtTheStartWithoutUsingTheKey()
    {
        using RegistryKey key = Open();
        StorePlainText(key);

        AWSConnectionData.ProtectStoredKey(Registry.CurrentUser, New);
        object first = key.GetValue("Key");
        AWSConnectionData.ProtectStoredKey(Registry.CurrentUser, New);

        AssertEncrypted(key);
        Assert.That(key.GetValue("Key"), Is.EqualTo(first));
        Assert.That(AWSConnectionData.Load(key), Is.EqualTo((KeyId, Secret)));
    }

    [Test]
    public void TheStartCreatesNoKeyForSomeoneWithoutAws()
    {
        AWSConnectionData.ProtectStoredKey(Registry.CurrentUser, New);

        using RegistryKey key = Registry.CurrentUser.OpenSubKey(New);
        Assert.That(key, Is.Null);
    }

    [Test]
    public void AValueCopiedFromTheEarlierProgramIsEncryptedAndNotCopiedAgain()
    {
        using (RegistryKey earlier = Registry.CurrentUser.CreateSubKey(Old))
            StorePlainText(earlier);
        using (RegistryKey key = Open())
            Assert.That(AWSConnectionData.Load(key), Is.EqualTo((KeyId, Secret)));

        using (RegistryKey key = Open())
        {
            AssertEncrypted(key);
            AWSConnectionData.Save(key, KeyId, "");
        }

        using (RegistryKey key = Open())
            Assert.That(AWSConnectionData.Load(key), Is.EqualTo((KeyId, "")));
    }

    [TestCase("dpapi:not base64")]
    [TestCase("dpapi:AAAA")]
    [TestCase("")]
    [TestCase(null)]
    public void AValueThatCannotBeReadIsNoSecret(string stored)
    {
        using RegistryKey key = Open();
        if (stored != null) key.SetValue("Key", stored);

        Assert.That(AWSConnectionData.Load(key), Is.EqualTo(("", "")));
        Assert.That(key.GetValue("Key"), Is.EqualTo(stored));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void TheWindowHidesTheSecret()
    {
        using AWSConnectionForm form = new();

        Assert.That(form.tbAccesKey.UseSystemPasswordChar, Is.True);
        Assert.That(form.tbAccesKeyID.UseSystemPasswordChar, Is.False);
    }

    private RegistryKey Open() => ConnectorRegistryKey.Open(Registry.CurrentUser, New, Old);

    private static void StorePlainText(RegistryKey key)
    {
        key.SetValue("KeyID", KeyId);
        key.SetValue("Key", Secret);
    }

    private static void AssertEncrypted(RegistryKey key) =>
        Assert.That(key.GetValue("Key"), Does.StartWith("dpapi:").And.Not.Contain(Secret));
}
