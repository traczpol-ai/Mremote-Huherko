using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential;
using HuherkoRemote.Messages;
using HuherkoRemote.Messages.MessageFilteringOptions;
using HuherkoRemote.Messages.MessageWriters;
using HuherkoRemote.Messages.WriterDecorators;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Forms.OptionsPages;
using HuherkoRemote.UI.Menu;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings.Registry;

/// <summary>
/// The policies that allow or forbid something in the whole program, checked by what the program then
/// writes, sends to the user or offers. The policies of single options are in <see cref="AdministratorPolicyTests"/>.
/// </summary>
[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class GeneralPolicyTests
{
    private static readonly string[] Passwords = ["made-up-1", "made-up-2", "made-up-3"];
    private static readonly string[] Usernames = ["some-user-1", "some-user-2", "some-user-3"];
    private static readonly string[] PasswordFields = ["Password", "RDGatewayPassword", "VNCProxyPassword"];
    private static readonly string[] UsernameFields = ["Username", "RDGatewayUsername", "VNCProxyUsername"];

    /// <summary>The policies that the tests of this class set.</summary>
    internal static readonly string[] Tested =
    [
        "AllowSavePasswords", "AllowSaveUsernames", "AllowExportPasswords", "AllowExportUsernames",
        "AllowLogging", "AllowNotifications", "AllowPopups",
        "AllowCheckForUpdates", "AllowCheckForUpdatesAutomatical", "AllowCheckForUpdatesManual"
    ];

    private PolicyRegistry _policies;
    private OptionsPageHost _host;

    [SetUp]
    public void Setup()
    {
        // Both start with the policies of the computer, not those of the test.
        _ = RegistryLoader.RegistrySettings;
        _ = CommonRegistrySettings.AllowLogging;
        _policies = new PolicyRegistry();
        _host = new OptionsPageHost();
    }

    [TearDown]
    public void Teardown()
    {
        CommonRegistrySettings.Load();
        _host.Dispose();
        _policies.Dispose();
    }

    [TestCase(null, true, true)]
    [TestCase("AllowSavePasswords", false, true)]
    [TestCase("AllowSaveUsernames", true, false)]
    public void WhatMustNotBeSavedIsInNoConnectionsFile(string policy, bool passwords, bool usernames)
    {
        Forbid("Credentials", policy);
        RootNodeInfo root = Connections(out ConnectionTreeModel model);

        AssertFields(Xml(root, model, new SaveFilter()), passwords, usernames);
        // Nor may an export contain what the program does not save.
        AssertFields(Xml(root, model, new SaveFilter().RestrictForExport()), passwords, usernames);
        AssertCsv(root, passwords, usernames);
    }

    [TestCase(null, true, true)]
    [TestCase("AllowSavePasswords", false, true)]
    [TestCase("AllowSaveUsernames", true, false)]
    public void WhatMustNotBeSavedIsNotInTheDatabase(string policy, bool password, bool username)
    {
        Forbid("Credentials", policy);
        RootNodeInfo root = Connections(out _);

        DataRow row = new DataTableSerializer(new SaveFilter(), new LegacyRijndaelCryptographyProvider(), new SecureString())
            .Serialize(root).Rows.Cast<DataRow>().Single(data => (string)data["Name"] == "server");

        // The fields of the gateway and the proxy are tested with the serializer.
        Assert.That(row["Password"], password ? Is.Not.Empty : Is.Empty);
        Assert.That(row["Username"], Is.EqualTo(username ? Usernames[0] : ""));
    }

    [TestCase(null, true, true)]
    [TestCase("AllowExportPasswords", false, true)]
    [TestCase("AllowExportUsernames", true, false)]
    public void WhatMustNotBeExportedIsSavedButNotExported(string policy, bool passwords, bool usernames)
    {
        Forbid("Credentials", policy);
        RootNodeInfo root = Connections(out ConnectionTreeModel model);

        AssertFields(Xml(root, model, new SaveFilter()), true, true);
        AssertFields(Xml(root, model, new SaveFilter().RestrictForExport()), passwords, usernames);
        AssertCsv(root, passwords, usernames);

        using FrmExport export = new();
        CheckBox passwordBox = (CheckBox)export.Controls.Find("chkPassword", true).Single();
        CheckBox usernameBox = (CheckBox)export.Controls.Find("chkUsername", true).Single();
        Assert.That((passwordBox.Enabled, passwordBox.Checked), Is.EqualTo((passwords, passwords)));
        Assert.That((usernameBox.Enabled, usernameBox.Checked), Is.EqualTo((usernames, usernames)));
    }

    [TestCase("AllowLogging", typeof(LogMessageTypeFilteringOptions), 4, "chkLogDebugMsgs", "chkLogInfoMsgs", "chkLogWarningMsgs", "chkLogErrorMsgs", "chkLogToCurrentDir", "chkLogToSyslog")]
    [TestCase("AllowNotifications", typeof(NotificationPanelMessageFilteringOptions), 4, "chkShowDebugInMC", "chkShowInfoInMC", "chkShowWarningInMC", "chkShowErrorInMC")]
    [TestCase("AllowNotifications", typeof(NotificationPanelSwitchOnMessageFilteringOptions), 3, "chkSwitchToMCInformation", "chkSwitchToMCWarnings", "chkSwitchToMCErrors")]
    [TestCase("AllowPopups", typeof(PopupMessageFilteringOptions), 4, "chkPopupDebug", "chkPopupInfo", "chkPopupWarning", "chkPopupError")]
    public void ForbiddenMessagesAreNotWritten(string policy, Type filter, int allowed, params string[] controls)
    {
        IMessageTypeFilteringOptions options = (IMessageTypeFilteringOptions)Activator.CreateInstance(filter);
        options.AllowDebugMessages = options.AllowInfoMessages = options.AllowWarningMessages = options.AllowErrorMessages = true;
        Assert.That(Written(options), Is.EqualTo(allowed), "without the policy");

        Forbid("Notifications", policy);
        using OptionsPage page = OpenPage(typeof(NotificationsPage), typeof(OptRegistryNotificationsPage));

        Assert.That(Written(options), Is.Zero, "with the policy");
        Assert.Multiple(() =>
        {
            foreach (string control in controls)
                Assert.That(OptionsPageHost.Find(page, control).Enabled, Is.False, control);
        });
        OptionsPageHost.Save(page);
        Assert.That(Written(options), Is.Zero, "after saving the options");
    }

    [TestCase(null, true, true)]
    [TestCase("AllowCheckForUpdates", false, false)]
    [TestCase("AllowCheckForUpdatesAutomatical", false, true)]
    [TestCase("AllowCheckForUpdatesManual", true, false)]
    public void ForbiddenChecksForUpdatesAreNotOffered(string policy, bool automatic, bool manual)
    {
        SettingsSnapshot.Set(OptionsUpdatesPage.Default, nameof(OptionsUpdatesPage.UpdateAddress), "https://updates.example/");
        OptionsUpdatesPage.Default.CheckForUpdatesOnStartup = true;
        Forbid("Updates", policy);

        using OptionsPage page = OpenPage(typeof(UpdatesPage), typeof(OptRegistryUpdatesPage));
        using HelpMenu menu = new();

        Assert.Multiple(() =>
        {
            Assert.That(OptionsUpdatesPage.Default.CheckForUpdatesOnStartup, Is.EqualTo(automatic));
            Assert.That(OptionsPageHost.Find(page, "chkCheckForUpdatesOnStartup").Enabled, Is.EqualTo(automatic));
            Assert.That(OptionsPageHost.Find(page, "btnUpdateCheckNow").Enabled, Is.EqualTo(manual));
            Assert.That(menu.DropDownItems["mMenToolsUpdate"].Enabled, Is.EqualTo(manual));
        });
        OptionsPageHost.Save(page);
        Assert.That(OptionsUpdatesPage.Default.CheckForUpdatesOnStartup, Is.EqualTo(automatic), "after saving the options");
    }

    private void Forbid(string path, string policy)
    {
        if (policy != null)
            _policies.Set(path, policy, "false");
        _policies.Read(() =>
        {
            CommonRegistrySettings.Load();
            return true;
        });
    }

    private OptionsPage OpenPage(Type page, Type reader) => _policies.Read(() =>
    {
        RegistryLoader.RegistrySettings[reader] = Activator.CreateInstance(reader);
        return OptionsPageHost.Open(page);
    });

    private static int Written(IMessageTypeFilteringOptions options)
    {
        IMessageWriter writer = Substitute.For<IMessageWriter>();
        MessageTypeFilterDecorator filter = new(options, writer);
        foreach (MessageClass messageClass in Enum.GetValues<MessageClass>())
            filter.Write(new HuherkoRemote.Messages.Message(messageClass, "text"));
        return writer.ReceivedCalls().Count();
    }

    private static RootNodeInfo Connections(out ConnectionTreeModel model)
    {
        ConnectionInfo connection = new()
        {
            Name = "server",
            Password = Passwords[0], RDGatewayPassword = Passwords[1], VNCProxyPassword = Passwords[2],
            Username = Usernames[0], RDGatewayUsername = Usernames[1], VNCProxyUsername = Usernames[2]
        };
        connection.Inheritance.TurnOffInheritanceCompletely();
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(connection);
        model = new ConnectionTreeModel();
        model.AddRootNode(root);
        return root;
    }

    private static XElement Xml(RootNodeInfo root, ConnectionTreeModel model, SaveFilter filter) =>
        XDocument.Parse(new XmlConnectionSerializerFactory().Build(new AeadCryptographyProvider(), model, filter).Serialize(root))
            .Descendants("Node").Single(node => (string)node.Attribute("Name") == "server");

    private static void AssertFields(XElement node, bool passwords, bool usernames) => Assert.Multiple(() =>
    {
        foreach (string field in PasswordFields)
            Assert.That(node.Attribute(field).Value, passwords ? Is.Not.Empty : Is.Empty, field);
        foreach (string field in UsernameFields)
            Assert.That(node.Attribute(field).Value, usernames ? Is.Not.Empty : Is.Empty, field);
    });

    private static void AssertCsv(RootNodeInfo root, bool passwords, bool usernames)
    {
        string csv = new CsvConnectionsSerializerNativeFormat(new SaveFilter(), Substitute.For<ICredentialRepositoryList>()).Serialize(root);
        Assert.Multiple(() =>
        {
            foreach (string password in Passwords)
                Assert.That(csv, passwords ? Does.Contain(password) : Does.Not.Contain(password));
            foreach (string username in Usernames)
                Assert.That(csv, usernames ? Does.Contain(username) : Does.Not.Contain(username));
        });
    }
}
