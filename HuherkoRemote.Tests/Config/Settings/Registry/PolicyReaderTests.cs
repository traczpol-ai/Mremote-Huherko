using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Tools.WindowsRegistry;
using Microsoft.Win32;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings.Registry;

[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)] // The policies of a page are checked against its controls.
public class PolicyReaderTests
{
    private readonly string _key = @"Software\HuherkoRemoteTest\Policy-" + Guid.NewGuid().ToString("N");
    private bool _dpapi;
    private bool _encryptAll;
    private BlockCipherEngines _engine;
    private BlockCipherModes _mode;

    [SetUp]
    public void Setup()
    {
        _dpapi = HuherkoRemote.Properties.OptionsSecurityPage.Default.UseDpapiProtection;
        _encryptAll = HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile;
        _engine = HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionEngine;
        _mode = HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode;
    }

    [TearDown]
    public void Teardown()
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.UseDpapiProtection = _dpapi;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = _encryptAll;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionEngine = _engine;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode = _mode;
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(_key, false);
    }

    [Test]
    public void AMistakeInOnePolicyLeavesTheOthersOfThePageInForce()
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.UseDpapiProtection = true;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = false;
        Set("UseDpapiProtection", "yes", RegistryValueKind.String);
        Set("EncryptCompleteConnectionsFile", "true", RegistryValueKind.String);

        OptRegistrySecurityPage page = new(RegistryHive.CurrentUser, _key);

        Assert.Multiple(() =>
        {
            Assert.That(page.UseDpapiProtection.IsSet, Is.False);
            Assert.That(HuherkoRemote.Properties.OptionsSecurityPage.Default.UseDpapiProtection, Is.True, "the user's choice stays");
            Assert.That(HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile, Is.True);
        });
    }

    // Upper and lower case count as the same in the check of the value, so they must when it is applied.
    [Test]
    public void TheCaseOfTheEncryptionPoliciesDoesNotMatter()
    {
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionEngine = BlockCipherEngines.Serpent;
        HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode = BlockCipherModes.CCM;
        Set("EncryptionEngine", "aes", RegistryValueKind.String);
        Set("EncryptionBlockCipherMode", "gcm", RegistryValueKind.String);

        _ = new OptRegistrySecurityPage(RegistryHive.CurrentUser, _key);

        Assert.That(HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionEngine, Is.EqualTo(BlockCipherEngines.AES));
        Assert.That(HuherkoRemote.Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode, Is.EqualTo(BlockCipherModes.GCM));
    }

    [TestCase("yes", RegistryValueKind.String)]
    [TestCase(1L, RegistryValueKind.QWord)]
    public void AnUnusableYesOrNoIsReportedOnce(object value, RegistryValueKind kind)
    {
        AssertReportedOnce<bool>(value, kind);
    }

    [TestCase(-1, RegistryValueKind.DWord)]
    [TestCase("14", RegistryValueKind.String)]
    public void AnUnusableNumberIsReportedOnce(object value, RegistryValueKind kind)
    {
        AssertReportedOnce<int>(value, kind);
    }

    [Test]
    public void AUsableOrMissingValueIsNotReported()
    {
        Set("Good", "false", RegistryValueKind.String);
        Set("Empty", "", RegistryValueKind.String);
        MessageCollector messages = new();

        WinRegistryEntry<bool> good = new WinRegistryEntry<bool>(RegistryHive.CurrentUser, _key, "Good").ReadPolicy(messages);
        new WinRegistryEntry<bool>(RegistryHive.CurrentUser, _key, "Empty").ReadPolicy(messages);
        new WinRegistryEntry<bool>(RegistryHive.CurrentUser, _key, "Missing").ReadPolicy(messages);

        Assert.That(good.IsSet, Is.True);
        Assert.That(messages.Messages, Is.Empty);
    }

    private void AssertReportedOnce<T>(object value, RegistryValueKind kind)
    {
        string name = "Policy" + Guid.NewGuid().ToString("N");
        Set(name, value, kind);
        MessageCollector messages = new();

        WinRegistryEntry<T> entry = new WinRegistryEntry<T>(RegistryHive.CurrentUser, _key, name).ReadPolicy(messages);
        new WinRegistryEntry<T>(RegistryHive.CurrentUser, _key, name).ReadPolicy(messages);

        Assert.That(entry.IsSet, Is.False);
        Assert.That(messages.Messages.Count(), Is.EqualTo(1));
        IMessage message = messages.Messages.First();
        Assert.That(message.Class, Is.EqualTo(MessageClass.WarningMsg));
        Assert.That(message.Text, Does.Contain(name));
    }

    private void Set(string name, object value, RegistryValueKind kind)
    {
        using RegistryKey key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_key);
        key.SetValue(name, value, kind);
    }
}
