using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Properties;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms.OptionsPages;

/// <summary>
/// Each control of the options is changed, the page is saved, and a new page has to show the change.
/// A control that is added without being saved fails here.
/// </summary>
/// <remarks>Themes and plugins are chosen from lists and have tests of their own.</remarks>
[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class OptionsRoundTripTests
{
    /// <summary>The controls that hold no option, and why.</summary>
    private static readonly Dictionary<string, string> NotSaved = new()
    {
        ["txtPasswdGenerator"] = "a tool: encrypts a password for the registry",
        ["txtCredentialsGeneratorPsswd"] = "a tool: encrypts a password for the registry",
        ["lblReleaseChannelExplanation"] = "a text",
        ["chkSaveConnectionsAfterEveryEdit"] = "hidden, the option is in the menu File",
        ["chkAlwaysShowConnectionTabs"] = "hidden, the tabs are always shown",
        ["chkOpenNewTabRightOfSelected"] = "hidden, never implemented",
        ["radioButton1"] = "the only choice: a backup to a file",
        ["radioButton2"] = "disabled, never implemented: a backup to the database",
        ["chkUseSQLServer"] = "saving it opens the database; see SqlServerPageSaveTests",
        ["huherkoComboBox4"] = "never implemented: network protocol",
        ["numericUpDown1"] = "never implemented: network packet size",
        ["numericUpDown2"] = "never implemented: connection timeout",
        ["numericUpDown3"] = "never implemented: execution timeout",
        ["huherkoTextBox5"] = "never implemented: host name in the certificate",
        ["huherkoCheckBox2"] = "never implemented: MARS",
        ["huherkoCheckBox3"] = "never implemented: Always Encrypted",
        ["huherkoCheckBox4"] = "never implemented: secure enclaves",
        ["huherkoComboBox2"] = "never implemented: encryption",
        ["huherkoComboBox3"] = "never implemented: protocol of the attestation",
        ["huherkoTextBox8"] = "never implemented: attestation of the enclave",
        ["huherkoTextBox11"] = "never implemented: address of the attestation",
        ["DCMSetupRdBtnC"] = "a tool: sets up the database",
        ["DCMSetupRdBtnV"] = "a tool: sets up the database",
        ["DCMSetupddschema"] = "a tool: sets up the database",
        ["DCMSetuptxtadmuser"] = "a tool: sets up the database",
        ["DCMSetuptxtadmpwd"] = "a tool: sets up the database",
        ["DCMSetuptxtdbname"] = "a tool: sets up the database",
        ["DCMSetuptxtuser"] = "a tool: sets up the database",
        ["DCMSetuptxtuserpwd"] = "a tool: sets up the database"
    };

    /// <summary>The controls that do not take just any value.</summary>
    private static readonly Dictionary<string, string> Values = new()
    {
        ["textBoxLogPath"] = Path.Combine(Path.GetTempPath(), "HuherkoRemoteOptionsTest.log"),
        ["txtConnectionsBackupPath"] = Path.GetTempPath().TrimEnd('\\'),
        ["txtBackupNameFormat"] = "changed.{0}.{1:yyyyMMdd-HHmmssffff}.backup",
        ["txtCustomPuttyPath"] = @"C:\changed\putty.exe",
        ["txtCredentialsUserViaAPI"] = "42",
        // The other types besides the one with a user name are not stored.
        ["txtSQLAuthType"] = "Windows Authentication"
    };

    private OptionsPageHost _host;

    [SetUp]
    public void Setup() => _host = new OptionsPageHost();

    [TearDown]
    public void Teardown() => _host.Dispose();

    [TestCase(typeof(StartupExitPage))]
    [TestCase(typeof(AppearancePage))]
    [TestCase(typeof(ConnectionsPage))]
    [TestCase(typeof(TabsPanelsPage))]
    [TestCase(typeof(NotificationsPage))]
    [TestCase(typeof(CredentialsPage))]
    [TestCase(typeof(SqlServerPage))]
    [TestCase(typeof(UpdatesPage))]
    [TestCase(typeof(SecurityPage))]
    [TestCase(typeof(AdvancedPage))]
    [TestCase(typeof(BackupPage))]
    public void AChangedControlIsTheSameAfterSaving(Type pageType)
    {
        string[] names;
        using (OptionsPage page = OptionsPageHost.Open(pageType))
            names = OptionsPageHost.Inputs(page).Select(control => control.Name).Where(name => !NotSaved.ContainsKey(name)).ToArray();
        Assert.That(names, Is.Not.Empty);

        Assert.Multiple(() =>
        {
            foreach (string name in names)
            {
                using SettingsSnapshot before = new();
                UseUsualOptions();

                object changed;
                using (OptionsPage page = OptionsPageHost.Open(pageType))
                {
                    Control control = OptionsPageHost.Find(page, name);
                    // Selected already: another button of the group is the change.
                    if (control is RadioButton { Checked: true }) continue;

                    object original = OptionsPageHost.ValueOf(control);
                    Change(control);
                    changed = OptionsPageHost.ValueOf(control);
                    Assert.That(changed, Is.Not.EqualTo(original), $"{name} was not changed by the test");
                    OptionsPageHost.Save(page);
                }

                using OptionsPage reopened = OptionsPageHost.Open(pageType);
                Assert.That(OptionsPageHost.ValueOf(OptionsPageHost.Find(reopened, name)), Is.EqualTo(changed), $"{name} after saving");
            }
        });
    }

    /// <summary>Options under which the controls that depend on another one are in use.</summary>
    private static void UseUsualOptions()
    {
        SettingsSnapshot.Set(OptionsUpdatesPage.Default, nameof(OptionsUpdatesPage.UpdateAddress), "https://updates.example/");
        SettingsSnapshot.Set(OptionsUpdatesPage.Default, nameof(OptionsUpdatesPage.CheckForUpdatesOnStartup), true);
        SettingsSnapshot.Set(OptionsUpdatesPage.Default, nameof(OptionsUpdatesPage.CheckForUpdatesFrequencyDays), 7);
        SettingsSnapshot.Set(OptionsDBsPage.Default, nameof(OptionsDBsPage.UseSQLServer), false);
        SettingsSnapshot.Set(OptionsDBsPage.Default, nameof(OptionsDBsPage.SQLUser), "user");
        SettingsSnapshot.Set(OptionsBackupPage.Default, nameof(OptionsBackupPage.BackupFileKeepCount), 10);
        // Nothing may be sent to another computer.
        SettingsSnapshot.Set(OptionsNotificationsPage.Default, nameof(OptionsNotificationsPage.SyslogServerHost), "127.0.0.1");
    }

    private static void Change(Control control)
    {
        if (Values.TryGetValue(control.Name, out string value))
        {
            if (control is ComboBox choice)
                choice.SelectedItem = value;
            else
                control.Text = value;
            return;
        }

        switch (control)
        {
            case CheckBox checkBox:
                checkBox.Checked = !checkBox.Checked;
                break;
            case RadioButton radioButton:
                radioButton.Checked = true;
                break;
            case NumericUpDown number:
                number.Value += number.Value < number.Maximum ? 1 : -1;
                break;
            case ComboBox comboBox:
                comboBox.SelectedIndex = (comboBox.SelectedIndex + 1) % comboBox.Items.Count;
                break;
            default:
                control.Text = "changed";
                break;
        }
    }
}
