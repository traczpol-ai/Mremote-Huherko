using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools.WindowsRegistry;
using HuherkoRemote.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings.Registry;

/// <summary>
/// Every policy of an options page: the value in the registry becomes the setting, the page shows it in a
/// control that the user cannot change, and saving the options leaves it as it is.
/// The policies that apply to the whole program are in <see cref="GeneralPolicyTests"/>.
/// </summary>
[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class AdministratorPolicyTests
{
    private const string Password = "made-up password";

    private static readonly string LogFile = Path.Combine(Path.GetTempPath(), "HuherkoRemotePolicyTest.log");

    private PolicyRegistry _policies;
    private OptionsPageHost _host;

    [SetUp]
    public void Setup()
    {
        _ = RegistryLoader.RegistrySettings; // starts with the policies of the computer, not those of the test
        _policies = new PolicyRegistry();
        _host = new OptionsPageHost();

        // Without a source of updates their page is off.
        SettingsSnapshot.Set(OptionsUpdatesPage.Default, nameof(OptionsUpdatesPage.UpdateAddress), "https://updates.example/");
        // DPAPI turns off the choice of the cipher.
        OptionsSecurityPage.Default.UseDpapiProtection = false;
    }

    [TearDown]
    public void Teardown()
    {
        _host.Dispose();
        _policies.Dispose();
    }

    [TestCaseSource(nameof(Policies))]
    public void ThePolicySetsTheOptionAndLocksIt(Policy policy)
    {
        foreach ((string name, object value) in policy.Requires)
            _policies.Set(policy.Path, name, value);

        policy.Settings[policy.Setting] = policy.Before;
        using (OptionsPage page = OpenPage(policy))
        {
            Assert.Multiple(() =>
            {
                foreach ((string control, _) in policy.Controls)
                    Assert.That(OptionsPageHost.Find(page, control).Enabled, Is.True, $"{control} without the policy");
            });
        }

        policy.Settings[policy.Setting] = policy.Before;
        _policies.Set(policy.Path, policy.Name, policy.Value);
        using (OptionsPage page = OpenPage(policy))
        {
            Assert.That(Current(policy), Is.EqualTo(policy.Expected), "the setting");
            Assert.Multiple(() =>
            {
                foreach ((string control, object expected) in policy.Controls)
                {
                    Assert.That(OptionsPageHost.ValueOf(OptionsPageHost.Find(page, control)), Is.EqualTo(expected), control);
                    Assert.That(OptionsPageHost.Find(page, control).Enabled, Is.False, $"{control} with the policy");
                }
            });

            OptionsPageHost.Save(page);
        }

        Assert.That(Current(policy), Is.EqualTo(policy.Expected), "the setting after saving the options");
    }

    [Test]
    public void EveryPolicyIsTested()
    {
        IEnumerable<string> ofPages = typeof(CommonRegistrySettings).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(CommonRegistrySettings).Namespace && type.Name.StartsWith("OptRegistry"))
            .SelectMany(type => type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            .Where(property => property.PropertyType == typeof(bool)
                               || (property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(WinRegistryEntry<>)))
            .Select(property => property.Name);
        IEnumerable<string> ofTheProgram = typeof(CommonRegistrySettings)
            .GetProperties(BindingFlags.Static | BindingFlags.Public).Select(property => property.Name);

        IEnumerable<string> tested = Policies().Select(policy => policy.Name).Concat(GeneralPolicyTests.Tested);

        Assert.That(ofPages.Concat(ofTheProgram).Except(tested), Is.Empty, "add the policy to Policies or to GeneralPolicyTests");
    }

    private OptionsPage OpenPage(Policy policy) => _policies.Read(() =>
    {
        RegistryLoader.RegistrySettings[policy.Reader] = Activator.CreateInstance(policy.Reader);
        return OptionsPageHost.Open(policy.Page);
    });

    // A password is encrypted again whenever it is saved.
    private static object Current(Policy policy)
    {
        object value = policy.Settings[policy.Setting];
        return Equals(policy.Expected, Password) ? OptionPasswords.Unprotect((string)value) : value;
    }

    /// <param name="Requires">Other policies of the same key without which this one has no effect.</param>
    /// <param name="Controls">The locked controls and what they show.</param>
    public sealed record Policy(Type Page, Type Reader, string Path, string Name, object Value, ApplicationSettingsBase Settings,
        string Setting, object Before, object Expected, (string Name, object Value)[] Requires, (string Name, object Value)[] Controls)
    {
        public override string ToString() => $"{Name}={(Name.Contains("Pass") ? "..." : Value)}";
    }

    private static IEnumerable<Policy> Policies()
    {
        PolicyKey appearance = new(typeof(AppearancePage), typeof(OptRegistryAppearancePage), @"Appearance\Options", OptionsAppearancePage.Default);
        PolicyKey connections = new(typeof(ConnectionsPage), typeof(OptRegistryConnectionsPage), @"Connections\Options", HuherkoRemote.Properties.Settings.Default);
        PolicyKey credentials = new(typeof(CredentialsPage), typeof(OptRegistryCredentialsPage), @"Credentials\Options", OptionsCredentialsPage.Default);
        PolicyKey notifications = new(typeof(NotificationsPage), typeof(OptRegistryNotificationsPage), @"Notifications\Options", OptionsNotificationsPage.Default);
        PolicyKey security = new(typeof(SecurityPage), typeof(OptRegistrySecurityPage), @"Security\Options", OptionsSecurityPage.Default);
        PolicyKey database = new(typeof(SqlServerPage), typeof(OptRegistrySqlServerPage), @"SQLServer\Options", OptionsDBsPage.Default);
        PolicyKey startup = new(typeof(StartupExitPage), typeof(OptRegistryStartupExitPage), @"StartupExit\Options", OptionsStartupExitPage.Default);
        PolicyKey tabs = new(typeof(TabsPanelsPage), typeof(OptRegistryTabsPanelsPage), @"TabsAndPanels\Options", OptionsTabsPanelsPage.Default);
        PolicyKey updates = new(typeof(UpdatesPage), typeof(OptRegistryUpdatesPage), @"Updates\Options", OptionsUpdatesPage.Default);

        (string, object)[] none = [];
        (string, object)[] custom = [("UseCredentials", "custom")];
        (string, object)[] useDatabase = [("UseSQLServer", "true")];
        (string, object)[] useEncryption = [.. useDatabase, ("SQLAlwaysEncrypted", "true")];
        (string, object)[] useEnclaves = [.. useEncryption, ("SQLSecureEnclaves", "true")];
        (string, object)[] useProxy = [("UseProxyForUpdates", "true")];
        (string, object)[] useProxyLogin = [("UseProxyForUpdates", "true"), ("UseProxyAuthentication", "true")];
        string protectedPassword = OptionPasswords.ProtectForThisComputer(Password);

        return
        [
            // The user names and passwords come first: they are what an administrator restricts most often.
            credentials.Value("UseCredentials", "noinfo", "EmptyCredentials", "custom", "noinfo", none, ("radCredentialsWindows", false), ("radCredentialsCustom", false)),
            credentials.Value("UseCredentials", "windows", "EmptyCredentials", "custom", "windows", none, ("radCredentialsNoInfo", false), ("radCredentialsCustom", false)),
            credentials.Value("UseCredentials", "custom", "EmptyCredentials", "noinfo", "custom", none, ("radCredentialsNoInfo", false), ("radCredentialsWindows", false)),
            credentials.Value("DefaultUsername", "policy user", "DefaultUsername", "before", "policy user", custom, ("txtCredentialsUsername", "policy user")),
            credentials.Value("DefaultPassword", protectedPassword, "DefaultPassword", "", Password, custom, ("txtCredentialsPassword", Password)),
            credentials.Value("DefaultDomain", "policy domain", "DefaultDomain", "before", "policy domain", custom, ("txtCredentialsDomain", "policy domain")),
            credentials.Value("UserViaAPIDefault", "42", "UserViaAPIDefault", "before", "42", custom, ("txtCredentialsUserViaAPI", "42")),
            credentials.Value("DefaultUsernameEnabled", "false", "DefaultUsername", "before", "", custom, ("txtCredentialsUsername", "")),
            credentials.Value("DefaultPasswordEnabled", "false", "DefaultPassword", OptionPasswords.Protect("before"), "", custom, ("txtCredentialsPassword", "")),
            credentials.Value("DefaultUserViaAPIEnabled", "false", "UserViaAPIDefault", "before", "", custom, ("txtCredentialsUserViaAPI", "")),

            .. security.YesNo("EncryptCompleteConnectionsFile", "EncryptCompleteConnectionsFile", "chkEncryptCompleteFile"),
            .. security.YesNo("UseDpapiProtection", "UseDpapiProtection", "chkUseDpapiProtection"),
            .. security.YesNo("UseWindowsHello", "UseWindowsHello", "chkUseWindowsHello"),
            .. security.YesNo("LockWithComputer", "LockWithComputer", "chkLockWithComputer"),
            security.Value("EncryptionEngine", "Serpent", "EncryptionEngine", BlockCipherEngines.AES, BlockCipherEngines.Serpent, none, ("comboBoxEncryptionEngine", "Serpent")),
            security.Value("EncryptionBlockCipherMode", "EAX", "EncryptionBlockCipherMode", BlockCipherModes.GCM, BlockCipherModes.EAX, none, ("comboBoxBlockCipher", "EAX")),
            security.Value("EncryptionKeyDerivationIterations", 20000, "EncryptionKeyDerivationIterations", 10000, 20000, none, ("numberBoxKdfIterations", 20000)),

            .. database.YesNo("UseSQLServer", "UseSQLServer", "chkUseSQLServer"),
            database.Value("SQLServerType", "mysql", "SQLServerType", "mssql", "mysql", useDatabase, ("txtSQLType", "MySQL - developed by Oracle")),
            database.Value("SQLHost", "policy.example", "SQLHost", "before", "policy.example", useDatabase, ("txtSQLServer", "policy.example")),
            database.Value("SQLDatabaseName", "policy database", "SQLDatabaseName", "before", "policy database", useDatabase, ("txtSQLDatabaseName", "policy database")),
            // The lock of the user name has tests of its own, with the page of the database.
            database.Value("SQLUser", "policy user", "SQLUser", "before", "policy user", useDatabase),
            database.Value("SQLPassword", protectedPassword, "SQLPass", "", Password, useDatabase, ("txtSQLPassword", Password)),
            .. database.YesNo("SQLReadOnly", "SQLReadOnly", "chkSQLReadOnly", useDatabase),
            .. database.YesNo("SQLTrustServerCertificate", "SQLTrustServerCertificate", "chkSQLTrustServerCertificate", useDatabase),
            database.Value("SQLConnectTimeout", 5, "SQLConnectTimeout", 0, 5, useDatabase, ("numSQLConnectTimeout", 5)),
            database.Value("SQLCommandTimeout", 60, "SQLCommandTimeout", 0, 60, useDatabase, ("numSQLCommandTimeout", 60)),
            database.Value("SQLPacketSize", 8192, "SQLPacketSize", 0, 8192, useDatabase, ("numSQLPacketSize", 8192)),
            database.Value("SQLNetworkProtocol", "Tcp", "SQLNetworkProtocol", "", "Tcp", useDatabase, ("cboSQLNetworkProtocol", "TCP/IP")),
            database.Value("SQLEncryption", "Mandatory", "SQLEncryption", "", "Mandatory", useDatabase, ("cboSQLEncryption", "Mandatory")),
            database.Value("SQLHostNameInCertificate", "db.example", "SQLHostNameInCertificate", "before", "db.example", useDatabase, ("txtSQLHostNameInCertificate", "db.example")),
            .. database.YesNo("SQLMultipleActiveResultSets", "SQLMultipleActiveResultSets", "chkSQLMars", useDatabase),
            .. database.YesNo("SQLAlwaysEncrypted", "SQLAlwaysEncrypted", "chkSQLAlwaysEncrypted", useDatabase),
            .. database.YesNo("SQLSecureEnclaves", "SQLSecureEnclaves", "chkSQLSecureEnclaves", useEncryption),
            database.Value("SQLAttestationProtocol", "AzureAttestation", "SQLAttestationProtocol", "", "AzureAttestation", useEnclaves, ("cboSQLAttestationProtocol", "Microsoft Azure Attestation")),
            database.Value("SQLAttestationUrl", "https://attestation.example/", "SQLAttestationUrl", "", "https://attestation.example/", [.. useEnclaves, ("SQLAttestationProtocol", "AzureAttestation")], ("txtSQLAttestationUrl", "https://attestation.example/")),
            database.Value("SQLAuthentication", "EntraInteractive", "SQLAuthentication", "", "EntraInteractive", useDatabase, ("txtSQLAuthType", "Microsoft Entra MFA")),

            .. appearance.YesNo("ShowDescriptionTooltipsInConTree", "ShowDescriptionTooltipsInTree", "chkShowDescriptionTooltipsInTree"),
            .. appearance.YesNo("ShowCompleteConFilePathInTitle", "ShowCompleteConsPathInTitle", "chkShowFullConnectionsFilePathInTitle"),
            .. appearance.YesNo("AlwaysShowSystemTrayIcon", "ShowSystemTrayIcon", "chkShowSystemTrayIcon"),
            .. appearance.YesNo("MinimizeToTray", "MinimizeToTray", "chkMinimizeToSystemTray"),
            .. appearance.YesNo("CloseToTray", "CloseToTray", "chkCloseToSystemTray"),

            .. connections.YesNo("SingleClickOnConnectionOpensIt", "SingleClickOnConnectionOpensIt", "chkSingleClickOnConnectionOpensIt"),
            .. connections.YesNo("SingleClickSwitchesToOpenConnection", "SingleClickSwitchesToOpenConnection", "chkSingleClickOnOpenedConnectionSwitchesToIt"),
            .. connections.YesNo("TrackActiveConnectionInConnectionTree", "TrackActiveConnectionInConnectionTree", "chkConnectionTreeTrackActiveConnection"),
            .. connections.YesNo("SetHostnameLikeDisplayName", "SetHostnameLikeDisplayName", "chkHostnameLikeDisplayName"),
            .. connections.YesNo("UseFilterSearch", "UseFilterSearch", "chkUseFilterSearch"),
            .. connections.YesNo("PlaceSearchBarAboveConnectionTree", "PlaceSearchBarAboveConnectionTree", "chkPlaceSearchBarAboveConnectionTree"),
            .. connections.YesNo("DoNotTrimUsername", "DoNotTrimUsername", "chkDoNotTrimUsername"),
            .. connections.YesNo("SlowClickRenameEnabled", "SlowClickRenameEnabled", "chkSlowClickRename"),
            .. connections.YesNo("ShowServerStatus", "ShowServerStatus", "chkShowServerStatus"),
            connections.Value("RdpReconnectionCount", 7, "RdpReconnectionCount", 5, 7, none, ("numRdpReconnectionCount", 7)),
            connections.Value("ConRDPOverallConnectionTimeout", 60, "ConRDPOverallConnectionTimeout", 20, 60, none, ("numRDPConTimeout", 60)),
            (connections with { Settings = OptionsBackupPage.Default }).Value("AutoSaveEveryMinutes", 15, "AutoSaveEveryMinutes", 0, 15, none, ("numAutoSave", 15)),

            .. notifications.YesNo("NfpWriteDebugMsgs", "NotificationPanelWriterWriteDebugMsgs", "chkShowDebugInMC"),
            .. notifications.YesNo("NfpWriteInfoMsgs", "NotificationPanelWriterWriteInfoMsgs", "chkShowInfoInMC"),
            .. notifications.YesNo("NfpWriteWarningMsgs", "NotificationPanelWriterWriteWarningMsgs", "chkShowWarningInMC"),
            .. notifications.YesNo("NfpWriteErrorMsgs", "NotificationPanelWriterWriteErrorMsgs", "chkShowErrorInMC"),
            .. notifications.YesNo("SwitchToMCOnInformation", "SwitchToMCOnInformation", "chkSwitchToMCInformation"),
            .. notifications.YesNo("SwitchToMCOnWarning", "SwitchToMCOnWarning", "chkSwitchToMCWarnings"),
            .. notifications.YesNo("SwitchToMCOnError", "SwitchToMCOnError", "chkSwitchToMCErrors"),
            .. notifications.YesNo("LogToApplicationDirectory", "LogToApplicationDirectory", "chkLogToCurrentDir"),
            notifications.Value("LogFilePath", LogFile, "LogFilePath", "before", LogFile, none, ("textBoxLogPath", LogFile), ("chkLogToCurrentDir", false)),
            .. notifications.YesNo("LfWriteDebugMsgs", "TextLogMessageWriterWriteDebugMsgs", "chkLogDebugMsgs"),
            .. notifications.YesNo("LfWriteInfoMsgs", "TextLogMessageWriterWriteInfoMsgs", "chkLogInfoMsgs"),
            .. notifications.YesNo("LfWriteWarningMsgs", "TextLogMessageWriterWriteWarningMsgs", "chkLogWarningMsgs"),
            .. notifications.YesNo("LfWriteErrorMsgs", "TextLogMessageWriterWriteErrorMsgs", "chkLogErrorMsgs"),
            .. notifications.YesNo("PuWriteDebugMsgs", "PopupMessageWriterWriteDebugMsgs", "chkPopupDebug"),
            .. notifications.YesNo("PuWriteInfoMsgs", "PopupMessageWriterWriteInfoMsgs", "chkPopupInfo"),
            .. notifications.YesNo("PuWriteWarningMsgs", "PopupMessageWriterWriteWarningMsgs", "chkPopupWarning"),
            .. notifications.YesNo("PuWriteErrorMsgs", "PopupMessageWriterWriteErrorMsgs", "chkPopupError"),

            startup.Value("StartupBehavior", "None", "StartMinimized", true, false, none, ("chkStartMinimized", false), ("chkStartFullScreen", false)),
            startup.Value("StartupBehavior", "Minimized", "StartMinimized", false, true, none, ("chkStartMinimized", true), ("chkStartFullScreen", false)),
            startup.Value("StartupBehavior", "FullScreen", "StartFullScreen", false, true, none, ("chkStartMinimized", false), ("chkStartFullScreen", true)),
            .. startup.YesNo("OpenConnectionsFromLastSession", "OpenConsFromLastSession", "chkReconnectOnStart"),
            .. startup.YesNo("EnforceSingleApplicationInstance", "SingleInstance", "chkSingleInstance"),

            .. tabs.YesNo("AlwaysShowPanelTabs", "AlwaysShowPanelTabs", "chkAlwaysShowPanelTabs"),
            .. tabs.YesNo("ShowLogonInfoOnTabs", "ShowLogonInfoOnTabs", "chkShowLogonInfoOnTabs"),
            .. tabs.YesNo("ShowProtocolOnTabs", "ShowProtocolOnTabs", "chkShowProtocolOnTabs"),
            .. tabs.YesNo("IdentifyQuickConnectTabs", "IdentifyQuickConnectTabs", "chkIdentifyQuickConnectTabs"),
            .. tabs.YesNo("DoubleClickOnTabClosesIt", "DoubleClickOnTabClosesIt", "chkDoubleClickClosesTab"),
            .. tabs.YesNo("AlwaysShowPanelSelectionDlg", "AlwaysShowPanelSelectionDlg", "chkAlwaysShowPanelSelectionDlg"),
            .. tabs.YesNo("CreateEmptyPanelOnStartUp", "CreateEmptyPanelOnStartUp", "chkCreateEmptyPanelOnStart"),
            .. tabs.YesNo("BindConnectionsAndConfigPanels", "BindConnectionsAndConfigPanels", "chkBindConnectionsAndConfigPanels"),
            .. tabs.YesNo("UseTerminalTitleForTabs", "UseTerminalTitleForTabs", "chkUseTerminalTitleForTabs"),
            tabs.Value("StartUpPanelName", "Policy panel", "StartUpPanelName", "before", "Policy panel", [("CreateEmptyPanelOnStartUp", "true")], ("txtBoxPanelName", "Policy panel")),

            // It has no control: the program does not ask the question any more.
            updates.Value("DisallowPromptForUpdatesPreference", "true", "CheckForUpdatesAsked", false, true, none),
            updates.Value("CheckForUpdatesFrequencyDays", 31, "CheckForUpdatesFrequencyDays", 7, 31, none, ("chkCheckForUpdatesOnStartup", true), ("cboUpdateCheckFrequency", Language.Monthly)),
            updates.Value("UpdateChannel", "Nightly", "UpdateChannel", "Stable", "Nightly", none, ("cboReleaseChannel", "Nightly")),
            .. updates.YesNo("UseProxyForUpdates", "UpdateUseProxy", "chkUseProxyForAutomaticUpdates"),
            updates.Value("ProxyAddress", "proxy.example", "UpdateProxyAddress", "before", "proxy.example", useProxy, ("txtProxyAddress", "proxy.example")),
            updates.Value("ProxyPort", 8081, "UpdateProxyPort", 80, 8081, useProxy, ("numProxyPort", 8081)),
            .. updates.YesNo("UseProxyAuthentication", "UpdateProxyUseAuthentication", "chkUseProxyAuthentication", useProxy),
            updates.Value("ProxyAuthUser", "policy user", "UpdateProxyAuthUser", "before", "policy user", useProxyLogin, ("txtProxyUsername", "policy user")),
            updates.Value("ProxyAuthPass", protectedPassword, "UpdateProxyAuthPass", "", Password, useProxyLogin, ("txtProxyPassword", Password))
        ];
    }

    private sealed record PolicyKey(Type Page, Type Reader, string Path, ApplicationSettingsBase Settings)
    {
        public Policy Value(string name, object value, string setting, object before, object expected, (string, object)[] requires, params (string, object)[] controls) =>
            new(Page, Reader, Path, name, value, Settings, setting, before, expected, requires, controls);

        public Policy[] YesNo(string name, string setting, string control, params (string, object)[] requires) =>
        [
            Value(name, "true", setting, false, true, requires, (control, true)),
            Value(name, "false", setting, true, false, requires, (control, false))
        ];
    }
}
