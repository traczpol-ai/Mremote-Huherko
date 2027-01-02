using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections.Multiuser;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.UI.Forms.OptionsPages;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms.OptionsPages
{
    /// <summary>
    /// Saving the SQL Server page must store what the user sees, and must not re-apply
    /// unchanged settings: a bad save makes every start fail (#3249).
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class SqlServerPageSaveTests
    {
        private bool _useSqlServer;
        private string _serverType;
        private string _host;
        private string _database;
        private string _user;
        private string _pass;
        private bool _readOnly;
        private bool _trustServerCertificate;
        private RemoteConnectionsSyncronizer _synchronizer;
        private SqlServerPage _page;

        [SetUp]
        public void Setup()
        {
            OptionsDBsPage settings = OptionsDBsPage.Default;
            _useSqlServer = settings.UseSQLServer;
            _serverType = settings.SQLServerType;
            _host = settings.SQLHost;
            _database = settings.SQLDatabaseName;
            _user = settings.SQLUser;
            _pass = settings.SQLPass;
            _readOnly = settings.SQLReadOnly;
            _trustServerCertificate = settings.SQLTrustServerCertificate;
            _synchronizer = Runtime.ConnectionsService.RemoteConnectionsSyncronizer;
        }

        [TearDown]
        public void Teardown()
        {
            _page?.Dispose();
            _page = null;

            OptionsDBsPage settings = OptionsDBsPage.Default;
            settings.UseSQLServer = _useSqlServer;
            settings.SQLServerType = _serverType;
            settings.SQLHost = _host;
            settings.SQLDatabaseName = _database;
            settings.SQLUser = _user;
            settings.SQLPass = _pass;
            settings.SQLReadOnly = _readOnly;
            settings.SQLTrustServerCertificate = _trustServerCertificate;
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer = _synchronizer;
        }

        private static void StoreSettings(bool useSqlServer, string host, string database, string user, string password)
        {
            OptionsDBsPage settings = OptionsDBsPage.Default;
            settings.UseSQLServer = useSqlServer;
            settings.SQLServerType = "mssql";
            settings.SQLHost = host;
            settings.SQLDatabaseName = database;
            settings.SQLUser = user;
            settings.SQLPass = new LegacyRijndaelCryptographyProvider().Encrypt(password, Runtime.EncryptionKey);
            settings.SQLReadOnly = false;
            settings.SQLTrustServerCertificate = false;
        }

        private SqlServerPage LoadPage()
        {
            _page = new SqlServerPage();
            _page.LoadSettings();
            return _page;
        }

        [Test]
        public void TheButtonsFitOnThePageInBothViews()
        {
            StoreSettings(true, "sql01.example.local", "HuherkoRemote", "", "");
            SqlServerPage page = LoadPage();
            System.Windows.Forms.Control[] buttons = new[] { "btnTestConnection", "btnPasswordEncryption", "btnOldCopies" }
                .Select(name => page.Controls.Find(name, true).Single()).ToArray();

            MethodInfo click = typeof(SqlServerPage).GetMethod("btnExpandOptions_Click", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int view = 0; view < 2; view++)
            {
                click!.Invoke(page, [null, EventArgs.Empty]);
                Assert.That(buttons[0].Bottom, Is.LessThanOrEqualTo(buttons[1].Top));
                Assert.That(buttons[1].Bottom, Is.LessThanOrEqualTo(buttons[2].Top));
                Assert.That(buttons[2].Bottom, Is.LessThanOrEqualTo(buttons[2].Parent!.ClientSize.Height));
            }
        }

        [Test]
        public void ServerAndDatabaseTypedInTheSimpleViewAreSaved()
        {
            StoreSettings(false, "", "", "", "");
            SqlServerPage page = LoadPage();

            // the simple view is what the page shows until "Advanced" is clicked
            page.huherkoTextBox2.Text = "sql01.example.local";
            page.huherkoTextBox1.Text = "HuherkoRemote";
            page.SaveSettings();

            Assert.That(OptionsDBsPage.Default.SQLHost, Is.EqualTo("sql01.example.local"));
            Assert.That(OptionsDBsPage.Default.SQLDatabaseName, Is.EqualTo("HuherkoRemote"));
        }

        [Test]
        public void ServerTypedInTheAdvancedViewIsShownInTheSimpleView()
        {
            StoreSettings(false, "", "", "", "");
            SqlServerPage page = LoadPage();

            page.txtSQLServer.Text = "sql02.example.local";

            Assert.That(page.huherkoTextBox2.Text, Is.EqualTo("sql02.example.local"));
        }

        [Test]
        public void StoredSqlLoginIsNotReplacedWhenThePageLoads()
        {
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            SqlServerPage page = LoadPage();

            Assert.That(page.txtSQLUsername.Text, Is.EqualTo("huherko_login"));
            page.SaveSettings();
            Assert.That(OptionsDBsPage.Default.SQLUser, Is.EqualTo("huherko_login"));
        }

        [Test]
        public void WindowsAuthenticationIsSavedAsAnEmptyUserName()
        {
            // an empty user name is what makes the connector use Windows authentication
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", "", "");
            SqlServerPage page = LoadPage();

            page.SaveSettings();

            Assert.That(OptionsDBsPage.Default.SQLUser, Is.Empty);
        }

        [Test]
        public void MySqlIsSavedAsTheTypeTheConnectorFactoryReads()
        {
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            SqlServerPage page = LoadPage();

            ((ComboBox)page.Controls.Find("txtSQLType", true).Single()).SelectedIndex = 1;
            page.SaveSettings();

            Assert.That(OptionsDBsPage.Default.SQLServerType, Is.EqualTo("mysql"));
        }

        [Test]
        public void UseSqlServerCheckboxDoesNotCoverTheServerFields()
        {
            StoreSettings(true, "", "", "", "");
            SqlServerPage page = LoadPage();
            page.Size = new System.Drawing.Size(656, 500);
            page.CreateControl();
            page.PerformLayout();

            Control checkBox = page.Controls.Find("chkUseSQLServer", true).Single();
            Control serverBlock = page.Controls.Find("pnlServerBlock", true).Single();

            Assert.That(serverBlock.Visible, Is.True);
            Assert.That(checkBox.Bounds.IntersectsWith(serverBlock.Bounds), Is.False,
                () => $"checkbox {checkBox.Bounds} overlaps server block {serverBlock.Bounds}");
        }

        [Test]
        public void SimpleViewCanBeShownAgainAfterTheAdvancedView()
        {
            StoreSettings(true, "", "", "", "");
            SqlServerPage page = LoadPage();
            page.Size = new System.Drawing.Size(656, 500);
            page.CreateControl();

            Control expandButton = page.Controls.Find("btnExpandOptions", true).Single();
            Control testButton = page.Controls.Find("btnTestConnection", true).Single();
            Control tabs = page.Controls.Find("tabCtrlSQL", true).Single();
            Control simpleView = page.Controls.Find("tableLayoutPanel1", true).Single();
            MethodInfo click = typeof(SqlServerPage).GetMethod("btnExpandOptions_Click", BindingFlags.NonPublic | BindingFlags.Instance);

            click.Invoke(page, [expandButton, EventArgs.Empty]);
            Assert.That(tabs.Visible, Is.True);
            Assert.That(expandButton.Bounds.IntersectsWith(tabs.Bounds), Is.False, "the button back to the simple view is covered by the tabs");
            Assert.That(testButton.Bounds.IntersectsWith(tabs.Bounds), Is.False, "Test connection is covered by the tabs");

            click.Invoke(page, [expandButton, EventArgs.Empty]);
            Assert.That(tabs.Visible, Is.False);
            Assert.That(simpleView.Visible, Is.True);
            Assert.That(expandButton.Bounds.IntersectsWith(simpleView.Bounds), Is.False);
        }

        [Test]
        public void UnchangedSettingsAreNotAppliedAgain()
        {
            StoreSettings(true, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer = null;
            SqlServerPage page = LoadPage();

            // applying would replace the synchronizer and reload the connections from the database
            page.SaveSettings();

            Assert.That(Runtime.ConnectionsService.RemoteConnectionsSyncronizer, Is.Null);
        }

        [Test]
        public void WindowsAuthenticationStaysEmptyWhenAnotherFieldChanges()
        {
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", "", "");
            SqlServerPage page = LoadPage();

            page.txtSQLServer.Text = "sql02.example.local";
            page.SaveSettings();

            Assert.That(OptionsDBsPage.Default.SQLHost, Is.EqualTo("sql02.example.local"));
            Assert.That(OptionsDBsPage.Default.SQLUser, Is.Empty);
        }

        [Test]
        public void PasswordStoredWithDpapiIsShownAndKept()
        {
            // the form OptionPasswords stores since the option passwords moved to DPAPI
            StoreSettings(true, "sql01.example.local", "HuherkoRemote", "huherko_login", "");
            OptionsDBsPage.Default.SQLPass = OptionPasswords.Protect("secret");
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer = null;
            SqlServerPage page = LoadPage();

            Assert.That(page.txtSQLPassword.Text, Is.EqualTo("secret"));
            page.SaveSettings();

            Assert.That(OptionPasswords.Unprotect(OptionsDBsPage.Default.SQLPass), Is.EqualTo("secret"));
            Assert.That(Runtime.ConnectionsService.RemoteConnectionsSyncronizer, Is.Null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TrustServerCertificateIsShownAndSaved(bool stored)
        {
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            OptionsDBsPage.Default.SQLTrustServerCertificate = stored;
            SqlServerPage page = LoadPage();
            CheckBox trust = (CheckBox)page.Controls.Find("chkSQLTrustServerCertificate", true).Single();

            Assert.That(trust.Checked, Is.EqualTo(stored));
            trust.Checked = !stored;
            page.SaveSettings();

            Assert.That(OptionsDBsPage.Default.SQLTrustServerCertificate, Is.EqualTo(!stored));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EncryptionThatIsNotCertainIsOnlySavedIfTheUserAcceptsIt(bool accepts)
        {
            StoreSettings(true, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            SqlServerPage page = LoadPage();
            int asked = 0;
            page.AcceptOptionalEncryption = () => { asked++; return accepts; };
            // Nothing is asked and nothing is loaded while the database is not in use.
            CheckBox use = (CheckBox)page.Controls.Find("chkUseSQLServer", true).Single();
            ComboBox encryption = (ComboBox)page.Controls.Find("cboSQLEncryption", true).Single();
            encryption.SelectedIndex = (int)DatabaseEncryption.Optional;
            use.Checked = false;
            typeof(SqlServerPage).GetMethod("ConfirmEncryption", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(page, null);
            Assert.That(asked, Is.Zero);

            use.Checked = true;
            typeof(SqlServerPage).GetMethod("ConfirmEncryption", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(page, null);

            Assert.That(asked, Is.EqualTo(1));
            Assert.That((DatabaseEncryption)encryption.SelectedIndex, Is.EqualTo(accepts ? DatabaseEncryption.Optional : DatabaseEncryption.Default));
        }

        [Test]
        public void OptionsThatMySqlDoesNotHaveCannotBeUsedWithIt()
        {
            StoreSettings(true, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            SqlServerPage page = LoadPage();
            string[] microsoftOnly = ["numSQLPacketSize", "txtSQLHostNameInCertificate", "chkSQLMars", "chkSQLAlwaysEncrypted"];
            string[] both = ["numSQLConnectTimeout", "numSQLCommandTimeout", "cboSQLNetworkProtocol", "cboSQLEncryption"];

            foreach (bool mySql in new[] { false, true })
            {
                ((ComboBox)page.Controls.Find("txtSQLType", true).Single()).SelectedIndex = mySql ? 1 : 0;
                Assert.Multiple(() =>
                {
                    foreach (string name in microsoftOnly)
                        Assert.That(page.Controls.Find(name, true).Single().Enabled, Is.EqualTo(!mySql), name);
                    foreach (string name in both)
                        Assert.That(page.Controls.Find(name, true).Single().Enabled, Is.True, name);
                });
            }
        }

        // an empty user name is Windows authentication
        [TestCase("huherko_login", true)]
        [TestCase("huherko_login", false)]
        [TestCase("", true)]
        [TestCase("", false)]
        public void TestConnectionOpensTheSameConnectionAsTheSavedSettings(string user, bool trustServerCertificate)
        {
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", user, "secret");
            OptionsDBsPage.Default.SQLTrustServerCertificate = !trustServerCertificate;
            SqlServerPage page = LoadPage();
            DatabaseConnectionTester tester = Substitute.For<DatabaseConnectionTester>();
            tester.TestConnectivity(default, default, default, default, default, default)
                  .ReturnsForAnyArgs(Task.FromResult(ConnectionTestResult.ConnectionSucceded));
            typeof(SqlServerPage).GetField("_databaseConnectionTester", BindingFlags.NonPublic | BindingFlags.Instance)
                                 .SetValue(page, tester);
            ((CheckBox)page.Controls.Find("chkSQLTrustServerCertificate", true).Single()).Checked = trustServerCertificate;
            MethodInfo click = typeof(SqlServerPage).GetMethod("btnTestConnection_Click", BindingFlags.NonPublic | BindingFlags.Instance);

            click.Invoke(page, [page.Controls.Find("btnTestConnection", true).Single(), EventArgs.Empty]);
            object[] tested = tester.ReceivedCalls().Single().GetArguments();
            page.SaveSettings();

            using IDatabaseConnector fromTest = DatabaseConnectorFactory.DatabaseConnector(
                (string)tested[0], (string)tested[1], (string)tested[2], (string)tested[3], (string)tested[4], (bool)tested[5]);
            using IDatabaseConnector fromSettings = DatabaseConnectorFactory.DatabaseConnectorFromSettings();

            Assert.That((string)tested[3], Is.EqualTo(user));
            Assert.That((bool)tested[5], Is.EqualTo(trustServerCertificate));
            // compared as a flag: a failure must not print a connection string
            Assert.That(fromTest.DbConnection().ConnectionString == fromSettings.DbConnection().ConnectionString, Is.True);
        }

        [Test]
        public void TestConnectionSaysWhereToGetAMissingDriver()
        {
            StoreSettings(true, "sql01.example.local", "HuherkoRemote", "", "");
            SqlServerPage page = LoadPage();
            page.Size = new System.Drawing.Size(656, 500);
            page.CreateControl();
            string shown = "";
            page.ShowMessage = text => shown = text;
            DatabaseConnectionTester tester = Substitute.For<DatabaseConnectionTester>();
            tester.TestConnectivity(default, default, default, default, default, default)
                  .ReturnsForAnyArgs(Task.FromResult(ConnectionTestResult.OdbcDriverMissing));
            typeof(SqlServerPage).GetField("_databaseConnectionTester", BindingFlags.NonPublic | BindingFlags.Instance)
                                 .SetValue(page, tester);
            MethodInfo click = typeof(SqlServerPage).GetMethod("btnTestConnection_Click", BindingFlags.NonPublic | BindingFlags.Instance);

            click.Invoke(page, [page.Controls.Find("btnTestConnection", true).Single(), EventArgs.Empty]);

            Control result = page.Controls.Find("lblTestConnectionResults", true).Single();
            System.Drawing.Size needed = TextRenderer.MeasureText(result.Text, result.Font,
                new System.Drawing.Size(result.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            Assert.Multiple(() =>
            {
                Assert.That(shown, Does.Contain(SqlServerOdbcDriver.DownloadUrl));
                Assert.That(result.Text, Does.Contain(Language.SqlServerOdbcDriverMissingShort));
                Assert.That(needed.Height, Is.LessThanOrEqualTo(result.Height), "the message is cut off");
            });
        }

        [Test]
        public void SettingsAreKeptWhenTheDriverIsMissing()
        {
            StoreSettings(false, "sql01.example.local", "HuherkoRemote", "huherko_login", "secret");
            SqlServerPage page = LoadPage();
            ((CheckBox)page.Controls.Find("chkUseSQLServer", true).Single()).Checked = true;
            page.txtSQLServer.Text = "sql02.example.local";
            Func<string, bool> isInstalled = SqlServerOdbcDriver.IsInstalled;
            SqlServerOdbcDriver.IsInstalled = _ => false;
            try
            {
                Assert.DoesNotThrow(page.SaveSettings);
            }
            finally
            {
                SqlServerOdbcDriver.IsInstalled = isInstalled;
                Runtime.ConnectionsService.RemoteConnectionsSyncronizer?.Dispose();
                Runtime.ConnectionsService.RemoteConnectionsSyncronizer = null;
            }

            Assert.Multiple(() =>
            {
                Assert.That(OptionsDBsPage.Default.UseSQLServer, Is.True);
                Assert.That(OptionsDBsPage.Default.SQLHost, Is.EqualTo("sql02.example.local"));
                Assert.That(OptionPasswords.Unprotect(OptionsDBsPage.Default.SQLPass), Is.EqualTo("secret"));
                Assert.That(Runtime.MessageCollector.Messages.Any(message => message.Text.Contains(SqlServerOdbcDriver.DownloadUrl)), Is.True);
            });
        }

        [Test]
        public void TestConnectionRunsItsHandler()
        {
            SqlServerPage page = LoadPage();
            Control testButton = page.Controls.Find("btnTestConnection", true).Single();

            // A control keeps its Click handlers in its Events list, under a key private to Control
            FieldInfo clickKey = typeof(Control).GetField("s_clickEvent", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(clickKey, Is.Not.Null, "Control no longer names its click key s_clickEvent");
            PropertyInfo events = typeof(System.ComponentModel.Component).GetProperty("Events", BindingFlags.NonPublic | BindingFlags.Instance);
            Delegate handlers = ((System.ComponentModel.EventHandlerList)events.GetValue(testButton))[clickKey.GetValue(null)];

            Assert.That(handlers?.GetInvocationList().Select(handler => handler.Method.Name), Does.Contain("btnTestConnection_Click"));
        }

        [Test]
        public void TrustServerCertificateCanBeReachedOnTheSecurityTab()
        {
            StoreSettings(true, "", "", "", "");
            SqlServerPage page = LoadPage();
            page.ApplyLanguage();
            page.Size = new System.Drawing.Size(656, 500);
            page.CreateControl();

            Control expandButton = page.Controls.Find("btnExpandOptions", true).Single();
            MethodInfo click = typeof(SqlServerPage).GetMethod("btnExpandOptions_Click", BindingFlags.NonPublic | BindingFlags.Instance);
            click.Invoke(page, [expandButton, EventArgs.Empty]);
            TabControl tabs = (TabControl)page.Controls.Find("tabCtrlSQL", true).Single();
            Control checkBox = page.Controls.Find("chkSQLTrustServerCertificate", true).Single();
            tabs.SelectedTab = (TabPage)page.Controls.Find("tabPage3", true).Single();
            ScrollableControl table = (ScrollableControl)checkBox.Parent;
            table.PerformLayout();

            // In view, or within the area the table scrolls over
            int bottomInContent = checkBox.Bottom - table.AutoScrollPosition.Y;
            bool inView = checkBox.Bottom <= table.ClientSize.Height;
            bool scrollsToIt = table.AutoScroll && bottomInContent <= table.DisplayRectangle.Height;

            Assert.Multiple(() =>
            {
                Assert.That(inView || scrollsToIt, Is.True,
                    $"the checkbox ends at {checkBox.Bottom}, the table shows {table.ClientSize.Height} and scrolls: {table.AutoScroll}");
                Assert.That(checkBox.Text, Is.EqualTo(Language.SqlTrustServerCertificateOption));
                Assert.That(checkBox.Left + checkBox.PreferredSize.Width, Is.LessThanOrEqualTo(table.ClientSize.Width),
                    "the text of the checkbox is cut off");
            });
        }

        [Test]
        public void UntrustedCertificateMessageFitsBelowTheAdvancedView()
        {
            StoreSettings(true, "", "", "", "");
            SqlServerPage page = LoadPage();
            page.Size = new System.Drawing.Size(656, 500);
            page.CreateControl();

            Control expandButton = page.Controls.Find("btnExpandOptions", true).Single();
            Control testButton = page.Controls.Find("btnTestConnection", true).Single();
            Control serverBlock = page.Controls.Find("pnlServerBlock", true).Single();
            Control result = page.Controls.Find("lblTestConnectionResults", true).Single();
            MethodInfo click = typeof(SqlServerPage).GetMethod("btnExpandOptions_Click", BindingFlags.NonPublic | BindingFlags.Instance);
            click.Invoke(page, [expandButton, EventArgs.Empty]);

            // the longest result Test connection shows, with the least room left below the tabs
            string message = Language.ConnectionOpenFailed + Environment.NewLine + Language.ServerCertificateNotTrusted;
            System.Drawing.Size needed = TextRenderer.MeasureText(message, result.Font,
                new System.Drawing.Size(result.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);

            Assert.Multiple(() =>
            {
                Assert.That(needed.Height, Is.LessThanOrEqualTo(result.Height), "the message is cut off");
                Assert.That(result.Bottom, Is.LessThanOrEqualTo(serverBlock.ClientSize.Height), "the result runs past the server block");
                Assert.That(result.Right, Is.LessThan(testButton.Left), "the result runs under Test connection");
            });
        }
    }
}
