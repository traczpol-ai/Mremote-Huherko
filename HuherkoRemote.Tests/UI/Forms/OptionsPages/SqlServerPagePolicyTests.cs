using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Properties;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.UI.Forms.OptionsPages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms.OptionsPages;

/// <summary>The SQL Server page on a computer where an administrator set the database.</summary>
[SupportedOSPlatform("windows")]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class SqlServerPagePolicyTests
{
    private const string Key = @"SQLServer\Options";

    private PolicyRegistry _policies;
    private SqlServerPage _page;
    private bool _useSqlServer;
    private string _host;
    private string _database;
    private string _user;

    [SetUp]
    public void Setup()
    {
        _policies = new PolicyRegistry();
        _useSqlServer = OptionsDBsPage.Default.UseSQLServer;
        _host = OptionsDBsPage.Default.SQLHost;
        _database = OptionsDBsPage.Default.SQLDatabaseName;
        _user = OptionsDBsPage.Default.SQLUser;

        OptionsDBsPage.Default.UseSQLServer = false;
        OptionsDBsPage.Default.SQLHost = "user.example";
        OptionsDBsPage.Default.SQLDatabaseName = "user database";
        OptionsDBsPage.Default.SQLUser = "user";
    }

    [TearDown]
    public void Teardown()
    {
        _page?.Dispose();
        _page = null;
        OptionsDBsPage.Default.UseSQLServer = _useSqlServer;
        OptionsDBsPage.Default.SQLHost = _host;
        OptionsDBsPage.Default.SQLDatabaseName = _database;
        OptionsDBsPage.Default.SQLUser = _user;
        _policies.Dispose();
    }

    [Test]
    public void TheServerSettingsAreShownWhenTheAdministratorTurnsTheDatabaseOn()
    {
        _policies.Set(Key, "UseSQLServer", "true");

        LoadPage();

        Assert.Multiple(() =>
        {
            Assert.That(Find("chkUseSQLServer").Enabled, Is.False);
            Assert.That(Find("pnlServerBlock").Visible, Is.True);
            Assert.That(Find("huherkoTextBox2").Enabled, Is.True, "the host is left to the user");
            Assert.That(Find("btnTestConnection").Enabled, Is.True);
        });
    }

    [TestCase("SQLHost", "policy.example", "txtSQLServer", "huherkoTextBox2")]
    [TestCase("SQLDatabaseName", "policy database", "txtSQLDatabaseName", "huherkoTextBox1")]
    [TestCase("SQLUser", "policy user", "txtSQLUsername", "huherkoTextBox4")]
    public void AValueOfTheAdministratorIsLockedInBothViews(string name, string value, string advanced, string simple)
    {
        _policies.Set(Key, "UseSQLServer", "true");
        _policies.Set(Key, name, value);

        LoadPage();

        Assert.Multiple(() =>
        {
            foreach (string box in new[] { advanced, simple })
            {
                Assert.That(Find(box).Text, Is.EqualTo(value), box);
                Assert.That(Find(box).Enabled, Is.False, box);
            }
            Assert.That(Find("txtSQLAuthType").Enabled, Is.EqualTo(name != "SQLUser"));
        });
    }

    // The policies read at the start are used up by the first page.
    [Test]
    public void ALaterPageIsLockedToo()
    {
        _policies.Set(Key, "UseSQLServer", "true");
        _policies.Set(Key, "SQLHost", "policy.example");

        LoadPage();
        _page.Dispose();
        LoadPage();

        Assert.That(Find("chkUseSQLServer").Enabled, Is.False);
        Assert.That(Find("txtSQLServer").Enabled, Is.False);
    }

    private void LoadPage()
    {
        // The first access reads the policies of the computer, which must not be those of the test.
        RegistryLoader.RegistrySettings.TryRemove(typeof(OptRegistrySqlServerPage), out _);
        _page = _policies.Read(() =>
        {
            SqlServerPage page = new();
            page.LoadRegistrySettings();
            page.LoadSettings();
            return page;
        });
    }

    private Control Find(string name) => _page.Controls.Find(name, true)[0];
}
