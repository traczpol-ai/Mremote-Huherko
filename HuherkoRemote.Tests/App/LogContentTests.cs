using System;
using System.Globalization;
using System.Linq;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>Fields in which users keep passwords do not get into the log.</summary>
[NonParallelizable]
public class LogContentTests
{
    private const string Secret = "made-up password";

    [Test]
    public void TheMessageAboutAConnectionLeavesOutTheDescriptionAndTheUserField()
    {
        ConnectionInfo info = new() { Hostname = "srv1.example", Protocol = ProtocolType.RDP, Description = Secret, UserField = Secret };
        CultureInfo culture = Language.Culture;
        try
        {
            string[] texts = CultureInfo.GetCultures(CultureTypes.AllCultures).Append(null).Select(language =>
            {
                Language.Culture = language;
                return ConnectionInitiator.ConnectedText(info, info);
            }).Distinct().ToArray();

            Assert.That(texts, Has.Length.GreaterThan(10), "The translations were not found.");
            Assert.That(texts, Has.All.Contain("srv1.example").And.All.Contain("RDP").And.All.Contain(Environment.UserName));
            Assert.That(texts, Has.None.Contain(Secret));
        }
        finally
        {
            Language.Culture = culture;
        }
    }

    [Test]
    public void TheMessageAboutAnExternalToolLeavesOutTheArguments()
    {
        ExternalTool tool = new("tool", "tool.exe", "-pw " + Secret);

        Assert.That(ExternalAppsLoader.LogText(tool), Is.EqualTo("Adding External App: tool tool.exe"));
    }
}
