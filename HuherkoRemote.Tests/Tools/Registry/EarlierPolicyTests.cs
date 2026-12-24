using System;
using HuherkoRemote.App.Info;
using HuherkoRemote.Tools.WindowsRegistry;
using Microsoft.Win32;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools.Registry;

/// <summary>Policies that an administrator set for mRemoteNG go on applying, unless Huherko Remote has its own.</summary>
public class EarlierPolicyTests
{
    private const RegistryHive Hive = RegistryHive.CurrentUser;
    private const string Name = "AllowExportPasswords";

    private readonly string _test = "\\Test-" + Guid.NewGuid().ToString("N");

    private string Key => WindowsRegistryInfo.RootKey + _test;
    private string EarlierKey => WindowsRegistryInfo.EarlierRootKey + _test;

    [TearDown]
    public void Teardown()
    {
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(EarlierKey, false);
    }

    [Test]
    public void TheRootKeysAreThoseOfTheProducts()
    {
        Assert.That(WindowsRegistryInfo.RootKey, Is.EqualTo(@"SOFTWARE\HuherkoRemote"));
        Assert.That(WindowsRegistryInfo.EarlierRootKey, Is.EqualTo(@"SOFTWARE\mRemoteNG"));
    }

    [TestCase(null, null, true)] // the default
    [TestCase(null, 0, false)]
    [TestCase(0, 1, false)]
    [TestCase(1, 0, true)]
    [TestCase(0, null, false)]
    public void APolicyOfHuherkoRemoteComesFirst(int? policy, int? earlierPolicy, bool expected)
    {
        if (policy != null) Set(Key, policy);
        if (earlierPolicy != null) Set(EarlierKey, earlierPolicy);

        Assert.That(new WinRegistry().GetBoolValue(Hive, Key, Name, true), Is.EqualTo(expected));

        WinRegistryEntry<bool> entry = new WinRegistryEntry<bool>(Hive, Key, Name).Read();
        Assert.That(entry.IsSet, Is.EqualTo(policy != null || earlierPolicy != null));
        if (entry.IsSet) Assert.That(entry.Value, Is.EqualTo(expected));
    }

    // The new key exists because of another policy, or has the value without content.
    [Test]
    public void AnEmptyPolicyDoesNotSwitchOffTheEarlierOne()
    {
        Set(Key, "", RegistryValueKind.String);
        Set(EarlierKey, 0);

        Assert.That(new WinRegistry().GetBoolValue(Hive, Key, Name, true), Is.False);
        Assert.That(new WinRegistryEntry<bool>(Hive, Key, Name).Read().IsSet, Is.True);
    }

    [Test]
    public void OtherKeysHaveNoFallback()
    {
        Assert.That(WindowsRegistryInfo.GetEarlierPath(@"SOFTWARE\Microsoft"), Is.Null);
        Assert.That(WindowsRegistryInfo.GetEarlierPath(@"SOFTWARE\HuherkoRemoteOther\Options"), Is.Null);
        Assert.That(WindowsRegistryInfo.GetEarlierPath(WindowsRegistryInfo.SecurityOptions), Is.EqualTo(@"SOFTWARE\mRemoteNG\Security\Options"));
    }

    private static void Set(string key, object value, RegistryValueKind kind = RegistryValueKind.DWord)
    {
        using RegistryKey registryKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key);
        registryKey.SetValue(Name, value, kind);
    }
}
