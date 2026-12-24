using System;
using ExternalConnectors;
using Microsoft.Win32;
using NUnit.Framework;

namespace HuherkoRemote.Tests.ExternalConnectors;

public class ConnectorRegistryKeyTests
{
    private readonly string _root = @"Software\HuherkoRemoteTest\Connectors-" + Guid.NewGuid().ToString("N");

    [TearDown]
    public void Teardown() => Registry.CurrentUser.DeleteSubKeyTree(_root, false);

    [Test]
    public void ValuesOfMRemoteAreCopiedOnceAndItsKeyStays()
    {
        using (RegistryKey earlier = Registry.CurrentUser.CreateSubKey(_root + @"\old"))
        {
            earlier.SetValue("URL", "https://vault.example.local");
            earlier.SetValue("Username", "anna");
        }

        using (RegistryKey key = Open())
        {
            Assert.That(key.GetValue("URL"), Is.EqualTo("https://vault.example.local"));
            Assert.That(key.GetValue("Username"), Is.EqualTo("anna"));
            key.SetValue("URL", "https://new.example.local");
        }

        using (RegistryKey key = Open())
            Assert.That(key.GetValue("URL"), Is.EqualTo("https://new.example.local"));
        using (RegistryKey earlier = Registry.CurrentUser.OpenSubKey(_root + @"\old"))
            Assert.That(earlier!.GetValue("URL"), Is.EqualTo("https://vault.example.local"));
    }

    [Test]
    public void WithoutValuesOfMRemoteTheKeyIsEmpty()
    {
        using RegistryKey key = Open();

        Assert.That(key.ValueCount, Is.Zero);
    }

    private RegistryKey Open() => ConnectorRegistryKey.Open(Registry.CurrentUser, _root + @"\new", _root + @"\old");
}
