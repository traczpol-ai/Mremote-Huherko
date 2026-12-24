using System;
using HuherkoRemote.App.Info;
using HuherkoRemote.App.Update;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>mRemoteNG is another program, so none of its builds may be offered as an update.</summary>
public class UpdateSourceTests
{
    [TestCase("https://mremoteng.org/")]
    [TestCase("https://MREMOTENG.ORG./")]
    [TestCase("https://www.mremoteng.org/updates/")]
    [TestCase("https://github.com/mRemoteNG/mRemoteNG/releases/")]
    [TestCase("https://raw.githubusercontent.com/mRemoteNG/mRemoteNG/develop/")]
    [TestCase("https://api.github.com/repos/mRemoteNG/mRemoteNG/")]
    [TestCase("http://updates.example.com/")]
    [TestCase("file:///C:/updates/")]
    [TestCase("updates")]
    [TestCase("")]
    [TestCase(null)]
    public void SourcesThatAreNotUsed(string address) =>
        Assert.That(UpdateChannelInfo.IsAllowedSource(address), Is.False);

    [TestCase("https://updates.example.com/")]
    [TestCase("https://notmremoteng.org/")]
    [TestCase("https://github.com/traczpol-ai/Mremote-Huherko/")]
    public void SourcesThatCanBeConfigured(string address) =>
        Assert.That(UpdateChannelInfo.IsAllowedSource(address), Is.True);

    [Test]
    public void NoSourceIsConfiguredByDefault() =>
        Assert.That(UpdateChannelInfo.IsUpdateSourceConfigured, Is.False);

    [Test]
    public void WithoutASourceNothingIsRequested()
    {
        AppUpdater updater = new();

        Assert.That(async () => await updater.GetUpdateInfoAsync(), Throws.InstanceOf<InvalidOperationException>());
        Assert.That(updater.CurrentUpdateInfo, Is.Null);
    }

    [Test]
    public void ADownloadOfTheOriginalProjectIsRecognized() =>
        Assert.That(UpdateChannelInfo.IsOriginalProject(UpdateInfo.FromString(Properties.Resources.update).DownloadAddress!), Is.True);
}
