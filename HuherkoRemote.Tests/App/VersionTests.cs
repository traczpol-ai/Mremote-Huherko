using System;
using HuherkoRemote.App.Info;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>Directory.Build.props sets the version.</summary>
public class VersionTests
{
    [Test]
    public void TheVersionSaysWhetherItIsADevelopmentBuild()
    {
        Version version = GeneralAppInfo.GetApplicationVersion();
        bool isRelease = Environment.GetEnvironmentVariable("HUHERKO_RELEASE") == "true";

        string number = version!.ToString(3);
        Assert.That(GeneralAppInfo.ApplicationVersion, Is.EqualTo(isRelease ? number : $"{number}-dev.{version.Revision}"));
        // SettingsFolderMigrator keeps options of earlier programs under 1.0.0.0.
        Assert.That(version, Is.GreaterThan(new Version(1, 0, 0, 0)));
    }
}
