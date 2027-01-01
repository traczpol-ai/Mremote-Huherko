using System;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections.Multiuser;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Security;
using HuherkoRemote.UI.Dialogs;
using System.IO;
using System.Text.RegularExpressions;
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
            huherkoLabel11.Text = Language.ProtocolLabel;
            huherkoLabel12.Text = Language.EncryptionLabel;
            huherkoLabel13.Text = Language.EnableAlwaysEncrypted;
            huherkoLabel14.Text = Language.EnableSecureEnclaves;
            huherkoLabel15.Text = Language.EnclaveAttestation;
            huherkoLabel16.Text = Language.UrlLabel;
            huherkoLabel17.Text = Language.EnableMARS;
            tabPage4.Text = Language.TabSetup;
            DCMSetupRdBtnC.Text = Language.CreateTableStructure;
            DCMSetupRdBtnV.Text = Language.VerifyTableStructure;
            DCMSetuplblschema.Text = Language.ChooseSchema;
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

            // The authentication type is not stored: an empty user name means Windows authentication
            // (see MSSqlDatabaseConnector). Select it before the user name, which it may overwrite.
            string storedUser = Properties.OptionsDBsPage.Default.SQLUser ?? string.Empty;
            int authTypeIndex = txtSQLAuthType.Items.IndexOf(storedUser.Length == 0 ? WindowsAuthentication : SqlServerAuthentication);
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

            bool sqlServerWasPreviouslyEnabled = Properties.OptionsDBsPage.Default.UseSQLServer;

            Properties.OptionsDBsPage.Default.UseSQLServer = chkUseSQLServer.Checked;
            Properties.OptionsDBsPage.Default.SQLServerType = SelectedServerType;
            Properties.OptionsDBsPage.Default.SQLHost = txtSQLServer.Text;
            Properties.OptionsDBsPage.Default.SQLDatabaseName = txtSQLDatabaseName.Text;
            Properties.OptionsDBsPage.Default.SQLUser = UserNameToSave;
            Properties.OptionsDBsPage.Default.SQLPass = OptionPasswords.Protect(txtSQLPassword.Text, Properties.OptionsDBsPage.Default.SQLPass);
            Properties.OptionsDBsPage.Default.SQLReadOnly = chkSQLReadOnly.Checked;
            Properties.OptionsDBsPage.Default.SQLTrustServerCertificate = chkSQLTrustServerCertificate.Checked;

            if (Properties.OptionsDBsPage.Default.UseSQLServer)
                ReinitializeSqlUpdater();
            else if (!Properties.OptionsDBsPage.Default.UseSQLServer && sqlServerWasPreviouslyEnabled)
                DisableSql();
        }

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
            imgConnectionStatus.Top = top + 5;
            lblTestConnectionResults.Top = top + 5;
        }

        private async void btnTestConnection_Click(object sender, EventArgs e)
        {
            string type = SelectedServerType;
            string server = txtSQLServer.Text;
            string database = txtSQLDatabaseName.Text;
            // what saving stores: with Windows authentication the box only shows who will connect
            string username = UserNameToSave;
            string password = txtSQLPassword.Text;

            lblTestConnectionResults.Text = Language.TestingConnection;
            imgConnectionStatus.Image = Properties.Resources.Loading_Spinner;
            btnTestConnection.Enabled = false;

            ConnectionTestResult connectionTestResult = await _databaseConnectionTester.TestConnectivity(type, server, database, username, password, chkSQLTrustServerCertificate.Checked);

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
                case "Microsoft Entra Default":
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

        private void SqlServerPage_Load(object sender, EventArgs e)
        {
            // Initial load
            RefreshSchemaFiles();

            // Attach the DropDown event handler
            DCMSetupddschema.DropDown += DCMSetupddschema_DropDown;
        }

        private void DCMSetupddschema_DropDown(object? sender, EventArgs e)
        {
            // Refresh files each time dropdown is opened
            RefreshSchemaFiles();
        }

        private void RefreshSchemaFiles()
        {
            try
            {
                // Store the currently selected item
                string? currentSelection = DCMSetupddschema.SelectedValue?.ToString();

                // Get the application's running directory
                string schemasFolder = Path.Combine(Application.StartupPath, "Schemas");

                // Check if Schemas folder exists
                if (!Directory.Exists(schemasFolder))
                {
                    DCMSetupddschema.DataSource = null;
                    DCMSetupddschema.Items.Clear();
                    DCMSetupddschema.Items.Add("Schemas folder not found");
                    return;
                }

                // Get all files matching the pattern
                var schemaFiles = Directory.GetFiles(schemasFolder, "confcons_*.xsd");

                if (schemaFiles.Length == 0)
                {
                    DCMSetupddschema.DataSource = null;
                    DCMSetupddschema.Items.Clear();
                    DCMSetupddschema.Items.Add("No schema files found");
                    return;
                }

                // Extract version numbers and sort
                var filesWithVersions = schemaFiles
                    .Select(file => new
                    {
                        FilePath = file,
                        FileName = Path.GetFileName(file),
                        Version = ExtractVersionNumber(file)
                    })
                    .OrderByDescending(x => x.Version)
                    .ToList();

                // Add files to ComboBox
                DCMSetupddschema.DataSource = filesWithVersions;
                DCMSetupddschema.DisplayMember = "FileName";
                DCMSetupddschema.ValueMember = "FilePath";

                // Try to restore the previous selection if it still exists
                if (!string.IsNullOrEmpty(currentSelection))
                {
                    var itemToSelect = filesWithVersions.FirstOrDefault(x => x.FilePath == currentSelection);
                    if (itemToSelect != null)
                    {
                        DCMSetupddschema.SelectedValue = itemToSelect.FilePath;
                    }
                    else if (filesWithVersions.Count > 0)
                    {
                        // Select the highest version if previous selection no longer exists
                        DCMSetupddschema.SelectedIndex = 0;
                    }
                }
                else if (filesWithVersions.Count > 0)
                {
                    // Select the highest version if there was no previous selection
                    DCMSetupddschema.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                DCMSetupddschema.DataSource = null;
                DCMSetupddschema.Items.Clear();
                DCMSetupddschema.Items.Add($"Error: {ex.Message}");
            }
        }

        private Version ExtractVersionNumber(string filePath)
        {
            string fileName = Path.GetFileNameWithoutExtension(filePath);
            var match = Regex.Match(fileName, @"confcons_v(\d+)_(\d+)");

            if (match.Success && match.Groups.Count == 3)
            {
                int major = int.Parse(match.Groups[1].Value);
                int minor = int.Parse(match.Groups[2].Value);
                return new Version(major, minor);
            }

            return new Version(0, 0);
        }
    }
}