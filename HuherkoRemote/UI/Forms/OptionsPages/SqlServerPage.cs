using System;
using System.Collections.Generic;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections.Multiuser;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Security;
using HuherkoRemote.UI.Dialogs;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Linq;

namespace HuherkoRemote.UI.Forms.OptionsPages
{
    [SupportedOSPlatform("windows")]
    public sealed partial class SqlServerPage
    {
        #region Private Fields
        private OptRegistrySqlServerPage pageRegSettingsInstance;
        private readonly DatabaseConnectionTester _databaseConnectionTester;
        private bool _useCurrentWindowsIdentity;
        private const string WindowsAuthentication = "Windows Authentication";
        private const string SqlServerAuthentication = "SQL Server Authentication";
        private const int MsSqlIndex = 0;
        private const int MySqlIndex = 1;
        #endregion

        public SqlServerPage()
        {
            InitializeComponent();
            ApplyTheme();
            PageIcon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.SQLDatabase_16x);
            _databaseConnectionTester = new DatabaseConnectionTester();
            pageRegSettingsInstance = new OptRegistrySqlServerPage(); // Initialize the field to avoid nullability issues

            // The simple view and the advanced tabs show the same values; keep them equal so
            // that saving stores what the user typed in either of them (#3249)
            LinkTextBoxes(huherkoTextBox2, txtSQLServer);
            LinkTextBoxes(huherkoTextBox1, txtSQLDatabaseName);
            LinkTextBoxes(huherkoTextBox4, txtSQLUsername);

            foreach (ComboBox choice in new[] { cboSQLNetworkProtocol, cboSQLEncryption, cboSQLAttestationProtocol })
                choice.SelectedIndex = 0;
            txtSQLType.SelectedIndexChanged += (_, _) => EnableAdvancedOptions();
            chkSQLAlwaysEncrypted.CheckedChanged += (_, _) => EnableAdvancedOptions();
            chkSQLSecureEnclaves.CheckedChanged += (_, _) => EnableAdvancedOptions();
            cboSQLAttestationProtocol.SelectedIndexChanged += (_, _) => EnableAdvancedOptions();
        }

        private static void LinkTextBoxes(TextBox first, TextBox second)
        {
            first.TextChanged += (_, _) => { if (second.Text != first.Text) second.Text = first.Text; };
            second.TextChanged += (_, _) => { if (first.Text != second.Text) first.Text = second.Text; };
        }

        public override string PageName
        {
            get => Language.SQLServer.TrimEnd(':');
            set { }
        }

        public override void ApplyLanguage()
        {
            base.ApplyLanguage();

            //lblExperimental.Text = Language.Experimental.ToUpper();
            //lblSQLInfo.Text = Language.SQLInfo;

            chkUseSQLServer.Text = Language.UseSQLServer;
            //lblSQLServer.Text = Language.Hostname;
            lblSQLDatabaseName.Text = Language.Database;
            lblSQLUsername.Text = Language.Username;
            lblSQLPassword.Text = Language.Password;
            lblSQLReadOnly.Text = Language.ReadOnly;
            btnTestConnection.Text = Language.TestConnection;
            btnPasswordEncryption.Text = Language.SqlEncryptionButton;
            btnOldCopies.Text = Language.SqlOldCopiesButton;

            lblSectionName.Text = Language.DatabaseConnectionManager;
            tabPage1.Text = Language.ServerAndCredentials;
            lblSQLAuthType.Text = Language.SqlAuthentication;
            lblSQLType.Text = Language.DatabasePlatform;
            tabPage2.Text = Language.ConnectionProperties;
            huherkoLabel19.Text = Language.NetworkPacketSize;
            huherkoLabel18.Text = Language.NetworkProtocol;
            huherkoLabel1.Text = Language.ConnectionTimeoutSeconds;
            huherkoLabel9.Text = Language.ExecutionTimeoutSeconds;
            tabPage3.Text = Language.TabSecurity;
            huherkoLabel7.Text = Language.TrustServerCertificate;
            chkSQLTrustServerCertificate.Text = Language.SqlTrustServerCertificateOption;
            huherkoLabel3.Text = Language.HostNameInCertificate;
            huherkoLabel11.Text = Language.EnclaveAttestation;
            huherkoLabel12.Text = Language.EncryptionLabel;
            huherkoLabel13.Text = Language.EnableAlwaysEncrypted;
            huherkoLabel14.Text = Language.EnableSecureEnclaves;
            huherkoLabel16.Text = Language.UrlLabel;
            huherkoLabel17.Text = Language.EnableMARS;
            tabPage4.Text = Language.TabSetup;
            DCMSetupRdBtnC.Text = Language.CreateTableStructure;
            DCMSetupRdBtnV.Text = Language.VerifyTableStructure;
            btnRunSetup.Text = Language.DatabaseSetupRun;
            foreach (Control number in new Control[] { numSQLConnectTimeout, numSQLCommandTimeout, numSQLPacketSize })
                frmtoolTip.SetToolTip(number, number == numSQLPacketSize ? Language.SqlPacketSizeHint : Language.SqlTimeoutHint);
            frmtoolTip.SetToolTip(chkSQLAlwaysEncrypted, Language.SqlAlwaysEncryptedHint);
            DCMSetuplbladminuser.Text = Language.DbAdminUser;
            DCMSetuplbluserpwd.Text = Language.DbUserPassword;
            DCMSetuplbluser.Text = Language.DbUser;
            DCMSetuplbldbname.Text = Language.DatabaseName;
            DCMSetuplbladminpwd.Text = Language.DbAdminPassword;
            btnExpandOptions.Text = Language.AdvancedExpand;
            huherkoLabel4.Text = Language.ServerNameOrIp;
            huherkoLabel5.Text = Language.DatabaseName;
            huherkoLabel6.Text = Language.UsernameLabel;

            lblRegistrySettingsUsedInfo.Text = Language.OptionsCompanyPolicyMessage;
        }

        public override void LoadSettings()
        {
            chkUseSQLServer.Checked = Properties.OptionsDBsPage.Default.UseSQLServer;
            txtSQLType.SelectedIndex = ServerTypeIndex(Properties.OptionsDBsPage.Default.SQLServerType);
            txtSQLServer.Text = Properties.OptionsDBsPage.Default.SQLHost;
            txtSQLDatabaseName.Text = Properties.OptionsDBsPage.Default.SQLDatabaseName;
            txtSQLPassword.Text = OptionPasswords.Unprotect(Properties.OptionsDBsPage.Default.SQLPass);
            chkSQLReadOnly.Checked = Properties.OptionsDBsPage.Default.SQLReadOnly;
            chkSQLTrustServerCertificate.Checked = Properties.OptionsDBsPage.Default.SQLTrustServerCertificate;

            // Only the types of Microsoft Entra are stored. Without one, an empty user name means Windows authentication
            // (see MSSqlDatabaseConnector). Select the type before the user name, which it may overwrite.
            string storedUser = Properties.OptionsDBsPage.Default.SQLUser ?? string.Empty;
            LoadAdvancedOptions(DatabaseConnectionOptions.FromSettings());
            DatabaseAuthentication authentication = DatabaseConnectionOptions.Parse<DatabaseAuthentication>(Properties.OptionsDBsPage.Default.SQLAuthentication);
            int authTypeIndex = authentication != DatabaseAuthentication.Default
                ? txtSQLAuthType.Items.IndexOf(EntraTypes.Single(type => type.Value == authentication).Key)
                : txtSQLAuthType.Items.IndexOf(storedUser.Length == 0 ? WindowsAuthentication : SqlServerAuthentication);
            if (authTypeIndex >= 0)
                txtSQLAuthType.SelectedIndex = authTypeIndex;
            if (!_useCurrentWindowsIdentity)
                txtSQLUsername.Text = storedUser;

            toggleSQLPageControls(chkUseSQLServer.Checked);
            lblTestConnectionResults.Text = string.Empty;
        }

        public override void SaveSettings()
        {
            base.SaveSettings();

            // Applying the settings reloads the connections from the database, so leave them
            // alone when nothing on this page changed (#3249)
            if (!SettingsChanged())
                return;

            ConfirmEncryption();
            DatabaseConnectionOptions options = ReadShownOptions();
            if (chkUseSQLServer.Checked && options.Problem(IsMySql, txtSQLServer.Text) is { } problem)
                ShowMessage(problem);
            else
                WarnAboutDriver(options);

            bool sqlServerWasPreviouslyEnabled = Properties.OptionsDBsPage.Default.UseSQLServer;

            Properties.OptionsDBsPage.Default.UseSQLServer = chkUseSQLServer.Checked;
            Properties.OptionsDBsPage.Default.SQLServerType = SelectedServerType;
            Properties.OptionsDBsPage.Default.SQLHost = txtSQLServer.Text;
            Properties.OptionsDBsPage.Default.SQLDatabaseName = txtSQLDatabaseName.Text;
            Properties.OptionsDBsPage.Default.SQLUser = UserNameToSave;
            Properties.OptionsDBsPage.Default.SQLPass = OptionPasswords.Protect(txtSQLPassword.Text, Properties.OptionsDBsPage.Default.SQLPass);
            Properties.OptionsDBsPage.Default.SQLReadOnly = chkSQLReadOnly.Checked;
            Properties.OptionsDBsPage.Default.SQLTrustServerCertificate = chkSQLTrustServerCertificate.Checked;
            SaveAdvancedOptions(options);

            if (Properties.OptionsDBsPage.Default.UseSQLServer)
                ReinitializeSqlUpdater();
            else if (!Properties.OptionsDBsPage.Default.UseSQLServer && sqlServerWasPreviouslyEnabled)
                DisableSql();
        }

        private bool IsMySql => txtSQLType.SelectedIndex == MySqlIndex;

        private static readonly Dictionary<string, DatabaseAuthentication> EntraTypes = new()
        {
            ["Microsoft Entra MFA"] = DatabaseAuthentication.EntraInteractive,
            ["Microsoft Entra Password"] = DatabaseAuthentication.EntraPassword,
            ["Microsoft Entra Integrated"] = DatabaseAuthentication.EntraIntegrated,
            ["Microsoft Entra Service Principal"] = DatabaseAuthentication.EntraServicePrincipal,
            ["Microsoft Entra Managed Identity"] = DatabaseAuthentication.EntraManagedIdentity
        };

        // The lists have the order of the enumerations.
        private DatabaseConnectionOptions ReadShownOptions() => new()
        {
            ConnectTimeout = (int)numSQLConnectTimeout.Value,
            CommandTimeout = (int)numSQLCommandTimeout.Value,
            PacketSize = DatabaseConnectionOptions.ValidPacketSize((int)numSQLPacketSize.Value),
            NetworkProtocol = (DatabaseNetworkProtocol)cboSQLNetworkProtocol.SelectedIndex,
            Encryption = (DatabaseEncryption)cboSQLEncryption.SelectedIndex,
            HostNameInCertificate = txtSQLHostNameInCertificate.Text.Trim(),
            MultipleActiveResultSets = chkSQLMars.Checked,
            AlwaysEncrypted = chkSQLAlwaysEncrypted.Checked,
            SecureEnclaves = chkSQLSecureEnclaves.Checked,
            Attestation = (EnclaveAttestation)cboSQLAttestationProtocol.SelectedIndex,
            AttestationUrl = txtSQLAttestationUrl.Text.Trim(),
            Authentication = EntraTypes.GetValueOrDefault(txtSQLAuthType.SelectedItem as string ?? "")
        };

        private void LoadAdvancedOptions(DatabaseConnectionOptions options)
        {
            numSQLConnectTimeout.Value = options.ConnectTimeout;
            numSQLCommandTimeout.Value = options.CommandTimeout;
            numSQLPacketSize.Value = options.PacketSize;
            cboSQLNetworkProtocol.SelectedIndex = (int)options.NetworkProtocol;
            cboSQLEncryption.SelectedIndex = (int)options.Encryption;
            txtSQLHostNameInCertificate.Text = options.HostNameInCertificate;
            chkSQLMars.Checked = options.MultipleActiveResultSets;
            chkSQLAlwaysEncrypted.Checked = options.AlwaysEncrypted;
            chkSQLSecureEnclaves.Checked = options.SecureEnclaves;
            cboSQLAttestationProtocol.SelectedIndex = (int)options.Attestation;
            txtSQLAttestationUrl.Text = options.AttestationUrl;
            EnableAdvancedOptions();
        }

        private static void SaveAdvancedOptions(DatabaseConnectionOptions options)
        {
            Properties.OptionsDBsPage settings = Properties.OptionsDBsPage.Default;
            settings.SQLConnectTimeout = options.ConnectTimeout;
            settings.SQLCommandTimeout = options.CommandTimeout;
            settings.SQLPacketSize = options.PacketSize;
            settings.SQLNetworkProtocol = Stored(options.NetworkProtocol);
            settings.SQLEncryption = Stored(options.Encryption);
            settings.SQLHostNameInCertificate = options.HostNameInCertificate;
            settings.SQLMultipleActiveResultSets = options.MultipleActiveResultSets;
            settings.SQLAlwaysEncrypted = options.AlwaysEncrypted;
            settings.SQLSecureEnclaves = options.SecureEnclaves;
            settings.SQLAttestationProtocol = Stored(options.Attestation);
            settings.SQLAttestationUrl = options.AttestationUrl;
            settings.SQLAuthentication = Stored(options.Authentication);

            static string Stored<T>(T value) where T : struct, Enum => value.Equals(default(T)) ? "" : value.ToString();
        }

        // What MySQL does not have, or what depends on another option, cannot be used. The values stay.
        private void EnableAdvancedOptions()
        {
            OptRegistrySqlServerPage policies = pageRegSettingsInstance?.UseSQLServer.IsSet == true ? pageRegSettingsInstance : null;
            bool isMicrosoft = !IsMySql;
            bool usesEnclaves = isMicrosoft && chkSQLAlwaysEncrypted.Checked && chkSQLSecureEnclaves.Checked;
            numSQLConnectTimeout.Enabled = policies?.SQLConnectTimeout.IsSet != true;
            numSQLCommandTimeout.Enabled = policies?.SQLCommandTimeout.IsSet != true;
            cboSQLNetworkProtocol.Enabled = policies?.SQLNetworkProtocol.IsSet != true;
            cboSQLEncryption.Enabled = policies?.SQLEncryption.IsSet != true;
            numSQLPacketSize.Enabled = isMicrosoft && policies?.SQLPacketSize.IsSet != true;
            txtSQLHostNameInCertificate.Enabled = isMicrosoft && policies?.SQLHostNameInCertificate.IsSet != true;
            chkSQLMars.Enabled = isMicrosoft && policies?.SQLMultipleActiveResultSets.IsSet != true;
            chkSQLAlwaysEncrypted.Enabled = isMicrosoft && policies?.SQLAlwaysEncrypted.IsSet != true;
            chkSQLSecureEnclaves.Enabled = isMicrosoft && chkSQLAlwaysEncrypted.Checked && policies?.SQLSecureEnclaves.IsSet != true;
            cboSQLAttestationProtocol.Enabled = usesEnclaves && policies?.SQLAttestationProtocol.IsSet != true;
            txtSQLAttestationUrl.Enabled = usesEnclaves && cboSQLAttestationProtocol.SelectedIndex > 0 && policies?.SQLAttestationUrl.IsSet != true;

            // MySQL has no Microsoft Entra.
            if (IsMySql && EntraTypes.ContainsKey(txtSQLAuthType.SelectedItem as string ?? "") && txtSQLAuthType.Enabled)
                txtSQLAuthType.SelectedItem = SqlServerAuthentication;
        }

        // The driver ignores what it does not know. The user should not take the option for one that works.
        private void WarnAboutDriver(DatabaseConnectionOptions options)
        {
            if (chkUseSQLServer.Checked && !IsMySql && options.DriverProblem(SqlServerOdbcDriver.FindVersion()) is { } problem)
                ShowMessage(problem);
        }

        /// <summary>Whether the user accepts a connection that may be neither encrypted nor verified. Replaced by tests.</summary>
        internal Func<bool> AcceptOptionalEncryption { get; set; } = () =>
            MessageBox.Show(Language.SqlEncryptionOptionalQuestion, Application.ProductName, MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        /// <summary>Goes back to the usual encryption unless the user has accepted the other one, here or earlier.</summary>
        private void ConfirmEncryption()
        {
            const int optional = (int)DatabaseEncryption.Optional;
            bool isInUse = Properties.OptionsDBsPage.Default.UseSQLServer
                           && DatabaseConnectionOptions.Parse<DatabaseEncryption>(Properties.OptionsDBsPage.Default.SQLEncryption) == DatabaseEncryption.Optional;
            if (cboSQLEncryption.SelectedIndex != optional || !chkUseSQLServer.Checked || isInUse || _optionalEncryptionAccepted) return;
            _optionalEncryptionAccepted = AcceptOptionalEncryption();
            if (!_optionalEncryptionAccepted) cboSQLEncryption.SelectedIndex = 0;
        }

        private bool _optionalEncryptionAccepted;

        // Windows authentication is stored as an empty user name; the box only shows who will connect
        private string UserNameToSave => _useCurrentWindowsIdentity ? string.Empty : txtSQLUsername.Text;

        // The list shows descriptions; DatabaseConnectorFactory and the registry settings use these codes
        private string SelectedServerType => txtSQLType.SelectedIndex == MySqlIndex ? "mysql" : "mssql";

        private static int ServerTypeIndex(string serverType)
        {
            // also reads the description that earlier versions of this page stored
            return serverType != null && serverType.StartsWith("mysql", StringComparison.OrdinalIgnoreCase) ? MySqlIndex : MsSqlIndex;
        }

        private bool SettingsChanged()
        {
            Properties.OptionsDBsPage settings = Properties.OptionsDBsPage.Default;

            return settings.UseSQLServer != chkUseSQLServer.Checked
                || settings.SQLReadOnly != chkSQLReadOnly.Checked
                || settings.SQLTrustServerCertificate != chkSQLTrustServerCertificate.Checked
                || DatabaseConnectionOptions.FromSettings() != ReadShownOptions()
                || (settings.SQLServerType ?? string.Empty) != SelectedServerType
                || (settings.SQLHost ?? string.Empty) != txtSQLServer.Text
                || (settings.SQLDatabaseName ?? string.Empty) != txtSQLDatabaseName.Text
                || (settings.SQLUser ?? string.Empty) != UserNameToSave
                || OptionPasswords.Unprotect(settings.SQLPass) != txtSQLPassword.Text;
        }

        public override void LoadRegistrySettings()
        {
            Type settingsType = typeof(OptRegistrySqlServerPage);
            RegistryLoader.RegistrySettings.TryGetValue(settingsType, out var settings);

            // The settings read at the start are there only for the first page; a later one reads them again
            pageRegSettingsInstance = settings as OptRegistrySqlServerPage ?? new OptRegistrySqlServerPage();

            RegistryLoader.Cleanup(settingsType);

            // Skip validation of SQL Server registry settings if not set in the registry.
            if (!pageRegSettingsInstance.UseSQLServer.IsSet)
                return;

            // Updates the visibility of the information label indicating whether registry settings are used.
            lblRegistrySettingsUsedInfo.Visible = true;
            DisableControl(chkUseSQLServer);

            // End validation of SQL Server registry settings if UseSQLServer is false.
            if (!Properties.OptionsDBsPage.Default.UseSQLServer)
                return;

            // ***
            // Disable controls based on the registry settings.
            //
            if (pageRegSettingsInstance.SQLServerType.IsSet)
                DisableControl(txtSQLType);

            if (pageRegSettingsInstance.SQLHost.IsSet)
            {
                DisableControl(txtSQLServer);
                DisableControl(huherkoTextBox2);
            }

            if (pageRegSettingsInstance.SQLDatabaseName.IsSet)
            {
                DisableControl(txtSQLDatabaseName);
                DisableControl(huherkoTextBox1);
            }

            if (pageRegSettingsInstance.SQLUser.IsSet)
            {
                // Another authentication type would replace the user name
                DisableControl(txtSQLAuthType);
                DisableControl(txtSQLUsername);
                DisableControl(huherkoTextBox4);
            }

            if (pageRegSettingsInstance.SQLPassword.IsSet)
                DisableControl(txtSQLPassword);

            if (pageRegSettingsInstance.SQLReadOnly.IsSet)
                DisableControl(chkSQLReadOnly);

            if (pageRegSettingsInstance.SQLTrustServerCertificate.IsSet)
                DisableControl(chkSQLTrustServerCertificate);

            if (pageRegSettingsInstance.SQLAuthentication.IsSet)
                DisableControl(txtSQLAuthType);

            EnableAdvancedOptions();
        }

        private static void ReinitializeSqlUpdater()
        {
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer?.Dispose();
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer = new RemoteConnectionsSyncronizer(new SqlConnectionsUpdateChecker());
            try
            {
                Runtime.ConnectionsService.LoadConnections(true, false, "");
                SqlEncryptionPrompt.OfferAfterLoad();
            }
            catch (Exception ex)
            {
                // The connections that are open stay open, and the options on the other pages still have to be saved.
                Runtime.MessageCollector.AddExceptionMessage(Language.LoadFromSqlFailed, ex, logOnly: false);
            }
        }

        private void DisableSql()
        {
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer?.Dispose();
            Runtime.ConnectionsService.RemoteConnectionsSyncronizer = null!;
            Runtime.LoadConnections(true);
        }

        private void chkUseSQLServer_CheckedChanged(object sender, EventArgs e)
        {
            toggleSQLPageControls(chkUseSQLServer.Checked);
        }

        /// <summary>
        /// Shows the settings of the server when it is used, also when an administrator decided that it is. The
        /// controls with a value from the administrator stay disabled on their own.
        /// </summary>
        /// <param name="useSQLServer">Flag indicating whether SQL server functionality is enabled.</param>
        private void toggleSQLPageControls(bool useSQLServer)
        {
            pnlServerBlock.Visible = useSQLServer;
            tableLayoutPanel1.Enabled = useSQLServer;
            btnTestConnection.Enabled = useSQLServer;
            btnPasswordEncryption.Enabled = useSQLServer;
            btnOldCopies.Enabled = useSQLServer;
            btnExpandOptions.Enabled = useSQLServer;
        }

        private bool _advancedOptionsVisible;

        private void btnExpandOptions_Click(object sender, EventArgs e)
        {
            _advancedOptionsVisible = !_advancedOptionsVisible;
            tabCtrlSQL.Visible = _advancedOptionsVisible;
            tableLayoutPanel1.Visible = !_advancedOptionsVisible;
            btnExpandOptions.Text = _advancedOptionsVisible ? "<< Simple" : Language.AdvancedExpand;

            // The tabs cover the simple view; keep the buttons and the test result below
            // whichever view is shown, so that the simple view can be brought back
            PlaceBelow(_advancedOptionsVisible ? tabCtrlSQL : tableLayoutPanel1);
        }

        private void PlaceBelow(Control view)
        {
            int top = view.Bottom + 6;
            btnTestConnection.Top = top;
            btnExpandOptions.Top = top;
            btnPasswordEncryption.Top = top + 31;
            btnOldCopies.Top = top + 62;
            imgConnectionStatus.Top = top + 5;
            lblTestConnectionResults.Top = top + 5;
        }

        private async void btnTestConnection_Click(object sender, EventArgs e)
        {
            ConfirmEncryption();
            DatabaseConnectionOptions options = ReadShownOptions();
            if (options.Problem(IsMySql, txtSQLServer.Text) is { } problem)
            {
                ShowMessage(problem);
                return;
            }

            WarnAboutDriver(options);
            string type = SelectedServerType;
            string server = txtSQLServer.Text;
            string database = txtSQLDatabaseName.Text;
            // what saving stores: with Windows authentication the box only shows who will connect
            string username = UserNameToSave;
            string password = txtSQLPassword.Text;

            lblTestConnectionResults.Text = Language.TestingConnection;
            imgConnectionStatus.Image = Properties.Resources.Loading_Spinner;
            btnTestConnection.Enabled = false;

            ConnectionTestResult connectionTestResult = await _databaseConnectionTester.TestConnectivity(type, server, database, username, password, chkSQLTrustServerCertificate.Checked, options);

            btnTestConnection.Enabled = true;

            switch (connectionTestResult)
            {
                case ConnectionTestResult.ConnectionSucceded:
                    UpdateConnectionImage(true);
                    lblTestConnectionResults.Text = Language.ConnectionSuccessful;
                    break;
                case ConnectionTestResult.ServerNotAccessible:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text =
                        BuildTestFailedMessage(string.Format(Language.ServerNotAccessible, server));
                    break;
                case ConnectionTestResult.CredentialsRejected:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text =
                        BuildTestFailedMessage(string.Format(Language.LoginFailedForUser, txtSQLUsername.Text));
                    break;
                case ConnectionTestResult.UnknownDatabase:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text =
                        BuildTestFailedMessage(string.Format(Language.DatabaseNotAvailable, database));
                    break;
                case ConnectionTestResult.ServerCertificateNotTrusted:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text = BuildTestFailedMessage(Language.ServerCertificateNotTrusted);
                    break;
                case ConnectionTestResult.OdbcDriverMissing:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text = BuildTestFailedMessage(Language.SqlServerOdbcDriverMissingShort);
                    ShowMessage(string.Format(Language.SqlServerOdbcDriverMissing, SqlServerOdbcDriver.DownloadUrl));
                    break;
                case ConnectionTestResult.UnknownError:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text = BuildTestFailedMessage(Language.RdpErrorUnknown);
                    break;
                default:
                    UpdateConnectionImage(false);
                    lblTestConnectionResults.Text = BuildTestFailedMessage(Language.RdpErrorUnknown);
                    break;
            }
        }

        private void btnPasswordEncryption_Click(object sender, EventArgs e) => SqlEncryptionPrompt.Manage(this);

        private void btnOldCopies_Click(object sender, EventArgs e) => SqlOldCopiesPrompt.Manage(this);

        /// <summary>Shows a text that is too long for the label. Replaced by tests.</summary>
        internal Action<string> ShowMessage { get; set; } = text =>
            MessageBox.Show(text, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);

        private void UpdateConnectionImage(bool connectionSuccess)
        {
            imgConnectionStatus.Image = connectionSuccess ? Properties.Resources.Test_16x : Properties.Resources.LogError_16x;
        }

        private string BuildTestFailedMessage(string specificMessage)
        {
            return Language.ConnectionOpenFailed + Environment.NewLine + specificMessage;
        }

        private void txtSQLAuthType_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (txtSQLAuthType.SelectedItem == null)
                return;

            string selectedValue = txtSQLAuthType.SelectedItem.ToString() ?? string.Empty;
            bool useCurrentWindowsIdentity = false;
            bool showPassword = false;
            bool allowUsernameEdit = true;
            string usernameLabel = "User name:";

            switch (selectedValue)
            {
                case WindowsAuthentication:
                    useCurrentWindowsIdentity = true;
                    allowUsernameEdit = false;
                    break;
                case SqlServerAuthentication:
                    showPassword = true;
                    usernameLabel = "Login:";
                    break;
                case "Microsoft Entra MFA":
                    break;
                case "Microsoft Entra Password":
                    showPassword = true;
                    break;
                case "Microsoft Entra Integrated":
                    useCurrentWindowsIdentity = true;
                    allowUsernameEdit = false;
                    break;
                case "Microsoft Entra Service Principal":
                    showPassword = true;
                    break;
                case "Microsoft Entra Managed Identity":
                    usernameLabel = "User assigned identity:";
                    break;
                default:
                    break;
            }

            bool userNameIsPolicy = pageRegSettingsInstance?.UseSQLServer.IsSet == true && pageRegSettingsInstance.SQLUser.IsSet;

            _useCurrentWindowsIdentity = useCurrentWindowsIdentity;
            lblSQLUsername.Text = usernameLabel;
            huherkoLabel6.Text = usernameLabel;
            lblSQLUsername.Enabled = allowUsernameEdit;
            txtSQLUsername.Enabled = allowUsernameEdit && !userNameIsPolicy;
            huherkoTextBox4.Enabled = allowUsernameEdit && !userNameIsPolicy;

            if (useCurrentWindowsIdentity)
            {
                string currentUser = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
                txtSQLUsername.Text = currentUser;
                huherkoTextBox4.Text = currentUser;
            }
            else if (!allowUsernameEdit)
            {
                txtSQLUsername.Text = string.Empty;
                huherkoTextBox4.Text = string.Empty;
            }

            lblSQLPassword.Visible = showPassword;
            txtSQLPassword.Visible = showPassword;
        }

        private async void btnRunSetup_Click(object sender, EventArgs e)
        {
            bool create = DCMSetupRdBtnC.Checked;
            string database = DCMSetuptxtdbname.Text.Trim();
            string user = DCMSetuptxtuser.Text.Trim();
            string password = DCMSetuptxtuserpwd.Text;
            if (txtSQLServer.Text.Trim().Length == 0 || database.Length == 0 || (create && user.Length > 0 && password.Length == 0))
            {
                ShowMessage(Language.DatabaseSetupFieldsMissing);
                return;
            }

            ConfirmEncryption();
            // The administrator signs in with a login of the server, or with Windows authentication without a user name.
            DatabaseConnectionOptions options = ReadShownOptions() with { Authentication = DatabaseAuthentication.Default };
            btnRunSetup.Enabled = false;
            try
            {
                DatabaseSetup setup = new(SelectedServerType, txtSQLServer.Text, database, DCMSetuptxtadmuser.Text.Trim(),
                                          DCMSetuptxtadmpwd.Text, chkSQLTrustServerCertificate.Checked, options);
                string result = await Task.Run(() => create ? setup.Create(user, password) : setup.Verify());
                if (create)
                {
                    txtSQLDatabaseName.Text = database;
                    if (user.Length > 0 && txtSQLAuthType.Enabled)
                    {
                        txtSQLAuthType.SelectedItem = SqlServerAuthentication;
                        txtSQLUsername.Text = user;
                        txtSQLPassword.Text = password;
                    }
                }

                ShowMessage(result);
            }
            catch (Exception ex)
            {
                // Only the message: a stack trace or the command could contain the password.
                Runtime.MessageCollector.AddMessage(HuherkoRemote.Messages.MessageClass.ErrorMsg, Language.DatabaseSetupFailed + Environment.NewLine + ex.Message, true);
                ShowMessage(Language.DatabaseSetupFailed + Environment.NewLine + ex.Message);
            }
            finally
            {
                btnRunSetup.Enabled = true;
            }
        }

        private void DCMSetupRdBtnV_CheckedChanged(object sender, EventArgs e)
        {
            if (DCMSetupRdBtnV.Checked)
            {
                DCMSetuplbluser.Visible = false;
                DCMSetuptxtuser.Visible = false;
                DCMSetuplbluserpwd.Visible = false;
                DCMSetuptxtuserpwd.Visible = false;
            }
        }

        private void DCMSetupRdBtnC_CheckedChanged(object sender, EventArgs e)
        {
            if (DCMSetupRdBtnC.Checked)
            {
                DCMSetuplbluser.Visible = true;
                DCMSetuptxtuser.Visible = true;
                DCMSetuplbluserpwd.Visible = true;
                DCMSetuptxtuserpwd.Visible = true;
            }
        }
    }
}