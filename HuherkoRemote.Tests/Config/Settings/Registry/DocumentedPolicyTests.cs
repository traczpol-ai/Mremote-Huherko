using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Properties;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings.Registry;

/// <summary>Policies whose effect depends on another policy or on what the user chose before.</summary>
[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)] // Some policies are checked against the controls of their page.
[NonParallelizable]
public class DocumentedPolicyTests
{
    private const string Log = @"C:\Logs\policy.log";

    private PolicyRegistry _policies;
    private bool _minimized;
    private bool _fullScreen;
    private bool _slowClickRename;
    private bool _logToApplicationDirectory;
    private string _logFilePath;

    [SetUp]
    public void Setup()
    {
        _policies = new PolicyRegistry();
        _minimized = OptionsStartupExitPage.Default.StartMinimized;
        _fullScreen = OptionsStartupExitPage.Default.StartFullScreen;
        _slowClickRename = HuherkoRemote.Properties.Settings.Default.SlowClickRenameEnabled;
        _logToApplicationDirectory = OptionsNotificationsPage.Default.LogToApplicationDirectory;
        _logFilePath = OptionsNotificationsPage.Default.LogFilePath;
    }

    [TearDown]
    public void Teardown()
    {
        OptionsStartupExitPage.Default.StartMinimized = _minimized;
        OptionsStartupExitPage.Default.StartFullScreen = _fullScreen;
        HuherkoRemote.Properties.Settings.Default.SlowClickRenameEnabled = _slowClickRename;
        OptionsNotificationsPage.Default.LogToApplicationDirectory = _logToApplicationDirectory;
        OptionsNotificationsPage.Default.LogFilePath = _logFilePath;
        _policies.Dispose();
    }

    // The main window applies both settings, so the one the user chose has to go.
    [TestCase("None", false, false)]
    [TestCase("Minimized", true, false)]
    [TestCase("FullScreen", false, true)]
    public void TheStartupPolicyReplacesTheChoiceOfTheUser(string policy, bool minimized, bool fullScreen)
    {
        OptionsStartupExitPage.Default.StartMinimized = !minimized;
        OptionsStartupExitPage.Default.StartFullScreen = !fullScreen;
        _policies.Set(@"StartupExit\Options", "StartupBehavior", policy);

        _policies.Read(() => new OptRegistryStartupExitPage());

        Assert.Multiple(() =>
        {
            Assert.That(OptionsStartupExitPage.Default.StartMinimized, Is.EqualTo(minimized));
            Assert.That(OptionsStartupExitPage.Default.StartFullScreen, Is.EqualTo(fullScreen));
        });
    }

    [TestCase("true", true, "before")]
    [TestCase("false", false, Log)]
    [TestCase(null, false, Log)]
    public void TheLogFilePathAppliesUnlessTheLogGoesToTheApplicationDirectory(string toApplicationDirectory, bool expected, string expectedPath)
    {
        OptionsNotificationsPage.Default.LogToApplicationDirectory = !expected;
        OptionsNotificationsPage.Default.LogFilePath = "before";
        if (toApplicationDirectory != null)
            _policies.Set(@"Notifications\Options", "LogToApplicationDirectory", toApplicationDirectory);
        _policies.Set(@"Notifications\Options", "LogFilePath", Log);

        _policies.Read(() => new OptRegistryNotificationsPage());

        Assert.Multiple(() =>
        {
            Assert.That(OptionsNotificationsPage.Default.LogToApplicationDirectory, Is.EqualTo(expected));
            Assert.That(OptionsNotificationsPage.Default.LogFilePath, Is.EqualTo(expectedPath));
        });
    }

    [Test]
    public void ThePageSaysThatTheSlowClickRenameIsSetByTheAdministrator()
    {
        _policies.Set(@"Connections\Options", "SlowClickRenameEnabled", "false");
        _ = RegistryLoader.RegistrySettings; // starts with the policies of the computer, not those of the test
        using ConnectionsPage page = new();

        _policies.Read(() =>
        {
            RegistryLoader.RegistrySettings[typeof(OptRegistryConnectionsPage)] = new OptRegistryConnectionsPage();
            page.LoadRegistrySettings();
            return true;
        });

        Assert.Multiple(() =>
        {
            Assert.That(page.Controls.Find("chkSlowClickRename", true)[0].Enabled, Is.False);
            Assert.That(((Label)page.Controls.Find("lblRegistrySettingsUsedInfo", true)[0]).Visible, Is.True);
        });
    }
}
