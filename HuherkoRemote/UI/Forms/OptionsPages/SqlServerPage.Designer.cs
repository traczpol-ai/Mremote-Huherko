using System;
using System.Windows.Forms;
using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Forms.OptionsPages
{

    public sealed partial class SqlServerPage : OptionsPage
    {

        //UserControl overrides dispose to clean up the component list.
        [System.Diagnostics.DebuggerNonUserCode()]
        protected override void Dispose(bool disposing) => base.Dispose(disposing);

        //NOTE: The following procedure is required by the Windows Form Designer
        //It can be modified using the Windows Form Designer.
        //Do not modify it using the code editor.
        [System.Diagnostics.DebuggerStepThrough()]
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(SqlServerPage));
            lblRegistrySettingsUsedInfo = new System.Windows.Forms.Label();
            lblSectionName = new System.Windows.Forms.Label();
            pnlServerBlock = new System.Windows.Forms.Panel();
            tabCtrlSQL = new System.Windows.Forms.TabControl();
            tabPage1 = new System.Windows.Forms.TabPage();
            pnlSQLCon = new System.Windows.Forms.TableLayoutPanel();
            chkSQLReadOnly = new System.Windows.Forms.CheckBox();
            txtSQLAuthType = new ComboBox();
            lblSQLAuthType = new HuherkoLabel();
            lblSQLReadOnly = new HuherkoLabel();
            lblSQLType = new HuherkoLabel();
            txtSQLType = new ComboBox();
            lblSQLServer = new HuherkoLabel();
            lblSQLUsername = new HuherkoLabel();
            lblSQLPassword = new HuherkoLabel();
            txtSQLServer = new HuherkoTextBox();
            txtSQLPassword = new HuherkoTextBox();
            txtSQLUsername = new HuherkoTextBox();
            tabPage2 = new System.Windows.Forms.TabPage();
            tableLayoutPanel2 = new System.Windows.Forms.TableLayoutPanel();
            txtSQLDatabaseName = new HuherkoTextBox();
            lblSQLDatabaseName = new HuherkoLabel();
            numSQLCommandTimeout = new System.Windows.Forms.NumericUpDown();
            numSQLConnectTimeout = new System.Windows.Forms.NumericUpDown();
            huherkoLabel19 = new HuherkoLabel();
            cboSQLNetworkProtocol = new ComboBox();
            huherkoLabel18 = new HuherkoLabel();
            huherkoLabel1 = new HuherkoLabel();
            huherkoLabel9 = new HuherkoLabel();
            numSQLPacketSize = new System.Windows.Forms.NumericUpDown();
            tabPage3 = new System.Windows.Forms.TabPage();
            tableLayoutPanel3 = new System.Windows.Forms.TableLayoutPanel();
            chkSQLTrustServerCertificate = new HuherkoCheckBox();
            huherkoLabel7 = new HuherkoLabel();
            txtSQLHostNameInCertificate = new HuherkoTextBox();
            huherkoLabel3 = new HuherkoLabel();
            cboSQLEncryption = new ComboBox();
            chkSQLMars = new HuherkoCheckBox();
            chkSQLSecureEnclaves = new HuherkoCheckBox();
            chkSQLAlwaysEncrypted = new HuherkoCheckBox();
            cboSQLAttestationProtocol = new ComboBox();
            huherkoLabel11 = new HuherkoLabel();
            huherkoLabel12 = new HuherkoLabel();
            huherkoLabel13 = new HuherkoLabel();
            huherkoLabel14 = new HuherkoLabel();
            huherkoLabel16 = new HuherkoLabel();
            huherkoLabel17 = new HuherkoLabel();
            txtSQLAttestationUrl = new HuherkoTextBox();
            tabPage4 = new System.Windows.Forms.TabPage();
            tableLayoutPanel4 = new System.Windows.Forms.TableLayoutPanel();
            DCMSetuptxtmandatory4 = new System.Windows.Forms.Label();
            DCMSetuptxtmandatory3 = new System.Windows.Forms.Label();
            DCMSetuptxtmandatory2 = new System.Windows.Forms.Label();
            DCMSetuptxtuserpwd = new HuherkoTextBox();
            DCMSetuptxtuser = new HuherkoTextBox();
            DCMSetuplbluserpwd = new System.Windows.Forms.Label();
            DCMSetuplbluser = new System.Windows.Forms.Label();
            DCMSetuptxtdbname = new HuherkoTextBox();
            DCMSetuplbldbname = new System.Windows.Forms.Label();
            DCMSetuptxtadmpwd = new HuherkoTextBox();
            DCMSetuplbladminpwd = new System.Windows.Forms.Label();
            DCMSetuptxtadmuser = new HuherkoTextBox();
            DCMSetupRdBtnC = new System.Windows.Forms.RadioButton();
            DCMSetupRdBtnV = new System.Windows.Forms.RadioButton();
            DCMSetuplbladminuser = new System.Windows.Forms.Label();
            btnRunSetup = new HuherkoButton();
            imgConnectionStatus = new System.Windows.Forms.PictureBox();
            lblTestConnectionResults = new HuherkoLabel();
            btnTestConnection = new HuherkoButton();
            btnExpandOptions = new HuherkoButton();
            btnPasswordEncryption = new HuherkoButton();
            btnOldCopies = new HuherkoButton();
            tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
            huherkoTextBox2 = new HuherkoTextBox();
            huherkoLabel4 = new HuherkoLabel();
            huherkoLabel5 = new HuherkoLabel();
            huherkoTextBox1 = new HuherkoTextBox();
            huherkoLabel6 = new HuherkoLabel();
            huherkoTextBox4 = new HuherkoTextBox();
            label1 = new System.Windows.Forms.Label();
            picboxLogo = new System.Windows.Forms.PictureBox();
            chkUseSQLServer = new System.Windows.Forms.CheckBox();
            frmtoolTip = new System.Windows.Forms.ToolTip(components);
            pnlServerBlock.SuspendLayout();
            tabCtrlSQL.SuspendLayout();
            tabPage1.SuspendLayout();
            pnlSQLCon.SuspendLayout();
            tabPage2.SuspendLayout();
            tableLayoutPanel2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numSQLCommandTimeout).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numSQLConnectTimeout).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numSQLPacketSize).BeginInit();
            tabPage3.SuspendLayout();
            tableLayoutPanel3.SuspendLayout();
            tabPage4.SuspendLayout();
            tableLayoutPanel4.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)imgConnectionStatus).BeginInit();
            tableLayoutPanel1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)picboxLogo).BeginInit();
            SuspendLayout();
            // 
            // lblRegistrySettingsUsedInfo
            // 
            lblRegistrySettingsUsedInfo.BackColor = System.Drawing.SystemColors.ControlLight;
            lblRegistrySettingsUsedInfo.Font = new System.Drawing.Font("Segoe UI", 9.75F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 204);
            lblRegistrySettingsUsedInfo.Dock = System.Windows.Forms.DockStyle.Top;
            lblRegistrySettingsUsedInfo.ForeColor = System.Drawing.Color.IndianRed;
            lblRegistrySettingsUsedInfo.Location = new System.Drawing.Point(0, 46);
            lblRegistrySettingsUsedInfo.Name = "lblRegistrySettingsUsedInfo";
            lblRegistrySettingsUsedInfo.Padding = new System.Windows.Forms.Padding(0, 2, 0, 0);
            lblRegistrySettingsUsedInfo.Size = new System.Drawing.Size(1128, 30);
            lblRegistrySettingsUsedInfo.TabIndex = 24;
            lblRegistrySettingsUsedInfo.Text = "Some settings are configured by your Administrator. Please contact your administrator for more information.";
            lblRegistrySettingsUsedInfo.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            lblRegistrySettingsUsedInfo.Visible = false;
            // 
            // lblSectionName
            // 
            lblSectionName.BackColor = System.Drawing.SystemColors.ControlLight;
            lblSectionName.Dock = System.Windows.Forms.DockStyle.Top;
            lblSectionName.Font = new System.Drawing.Font("Segoe UI", 15.75F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 204);
            lblSectionName.ForeColor = System.Drawing.SystemColors.ControlText;
            lblSectionName.Location = new System.Drawing.Point(0, 0);
            lblSectionName.Margin = new System.Windows.Forms.Padding(10, 10, 3, 0);
            lblSectionName.Name = "lblSectionName";
            lblSectionName.Padding = new System.Windows.Forms.Padding(0, 2, 0, 0);
            lblSectionName.Size = new System.Drawing.Size(656, 46);
            lblSectionName.TabIndex = 26;
            lblSectionName.Text = "Database Connection Manager";
            // 
            // pnlServerBlock
            // 
            pnlServerBlock.BackColor = System.Drawing.SystemColors.ControlLight;
            pnlServerBlock.Controls.Add(tabCtrlSQL);
            pnlServerBlock.Controls.Add(imgConnectionStatus);
            pnlServerBlock.Controls.Add(lblTestConnectionResults);
            pnlServerBlock.Controls.Add(btnTestConnection);
            pnlServerBlock.Controls.Add(btnExpandOptions);
            pnlServerBlock.Controls.Add(btnPasswordEncryption);
            pnlServerBlock.Controls.Add(btnOldCopies);
            pnlServerBlock.Controls.Add(tableLayoutPanel1);
            pnlServerBlock.Controls.Add(label1);
            pnlServerBlock.Controls.Add(picboxLogo);
            pnlServerBlock.Dock = System.Windows.Forms.DockStyle.Top;
            pnlServerBlock.Location = new System.Drawing.Point(0, 116);
            pnlServerBlock.Margin = new System.Windows.Forms.Padding(12, 8, 12, 0);
            pnlServerBlock.Name = "pnlServerBlock";
            pnlServerBlock.Padding = new System.Windows.Forms.Padding(12, 8, 12, 12);
            pnlServerBlock.Size = new System.Drawing.Size(656, 395);
            pnlServerBlock.TabIndex = 27;
            pnlServerBlock.Visible = false;
            // 
            // tabCtrlSQL
            // 
            tabCtrlSQL.Controls.Add(tabPage1);
            tabCtrlSQL.Controls.Add(tabPage2);
            tabCtrlSQL.Controls.Add(tabPage3);
            tabCtrlSQL.Controls.Add(tabPage4);
            tabCtrlSQL.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            tabCtrlSQL.Location = new System.Drawing.Point(12, 8);
            tabCtrlSQL.Name = "tabCtrlSQL";
            tabCtrlSQL.SelectedIndex = 0;
            tabCtrlSQL.Size = new System.Drawing.Size(632, 277);
            tabCtrlSQL.TabIndex = 33;
            tabCtrlSQL.Visible = false;
            // 
            // tabPage1
            // 
            tabPage1.Controls.Add(pnlSQLCon);
            tabPage1.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
            tabPage1.Location = new System.Drawing.Point(4, 22);
            tabPage1.Name = "tabPage1";
            tabPage1.Padding = new System.Windows.Forms.Padding(3);
            tabPage1.Size = new System.Drawing.Size(473, 251);
            tabPage1.TabIndex = 0;
            tabPage1.Text = "Server & Credentials";
            tabPage1.UseVisualStyleBackColor = true;
            // 
            // pnlSQLCon
            // 
            pnlSQLCon.ColumnCount = 2;
            pnlSQLCon.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 160F));
            pnlSQLCon.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            pnlSQLCon.Controls.Add(chkSQLReadOnly, 1, 7);
            pnlSQLCon.Controls.Add(txtSQLAuthType, 1, 3);
            pnlSQLCon.Controls.Add(lblSQLAuthType, 0, 3);
            pnlSQLCon.Controls.Add(lblSQLReadOnly, 0, 7);
            pnlSQLCon.Controls.Add(lblSQLType, 0, 0);
            pnlSQLCon.Controls.Add(txtSQLType, 1, 0);
            pnlSQLCon.Controls.Add(lblSQLServer, 0, 1);
            pnlSQLCon.Controls.Add(lblSQLUsername, 0, 4);
            pnlSQLCon.Controls.Add(lblSQLPassword, 0, 5);
            pnlSQLCon.Controls.Add(txtSQLServer, 1, 1);
            pnlSQLCon.Controls.Add(txtSQLPassword, 1, 5);
            pnlSQLCon.Controls.Add(txtSQLUsername, 1, 4);
            pnlSQLCon.Location = new System.Drawing.Point(-3, 9);
            pnlSQLCon.Name = "pnlSQLCon";
            pnlSQLCon.RowCount = 9;
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 26F));
            pnlSQLCon.RowStyles.Add(new System.Windows.Forms.RowStyle());
            pnlSQLCon.Size = new System.Drawing.Size(458, 223);
            pnlSQLCon.TabIndex = 23;
            // 
            // chkSQLReadOnly
            // 
            chkSQLReadOnly.Anchor = System.Windows.Forms.AnchorStyles.Left;
            chkSQLReadOnly.AutoSize = true;
            chkSQLReadOnly.Location = new System.Drawing.Point(163, 188);
            chkSQLReadOnly.Name = "chkSQLReadOnly";
            chkSQLReadOnly.Size = new System.Drawing.Size(15, 14);
            chkSQLReadOnly.TabIndex = 24;
            chkSQLReadOnly.TextAlign = System.Drawing.ContentAlignment.TopCenter;
            chkSQLReadOnly.UseVisualStyleBackColor = true;
            // 
            // txtSQLAuthType
            // 
            txtSQLAuthType.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLAuthType.DropDownStyle = ComboBoxStyle.DropDownList;
            txtSQLAuthType.FormattingEnabled = true;
            txtSQLAuthType.IntegralHeight = false;
            txtSQLAuthType.Items.AddRange(new object[] { "Windows Authentication", "SQL Server Authentication", "Microsoft Entra MFA", "Microsoft Entra Password", "Microsoft Entra Integrated", "Microsoft Entra Service Principal", "Microsoft Entra Managed Identity" });
            txtSQLAuthType.Location = new System.Drawing.Point(163, 81);
            txtSQLAuthType.Name = "txtSQLAuthType";
            txtSQLAuthType.Size = new System.Drawing.Size(292, 23);
            txtSQLAuthType.TabIndex = 24;
            txtSQLAuthType.SelectedIndexChanged += txtSQLAuthType_SelectedIndexChanged;
            // 
            // lblSQLAuthType
            // 
            lblSQLAuthType.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLAuthType.Location = new System.Drawing.Point(3, 78);
            lblSQLAuthType.Name = "lblSQLAuthType";
            lblSQLAuthType.Size = new System.Drawing.Size(154, 26);
            lblSQLAuthType.TabIndex = 23;
            lblSQLAuthType.Text = "Autentifcation:";
            lblSQLAuthType.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // lblSQLReadOnly
            // 
            lblSQLReadOnly.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLReadOnly.Location = new System.Drawing.Point(3, 182);
            lblSQLReadOnly.Name = "lblSQLReadOnly";
            lblSQLReadOnly.Size = new System.Drawing.Size(154, 26);
            lblSQLReadOnly.TabIndex = 22;
            lblSQLReadOnly.Text = "Access for Read Only:";
            lblSQLReadOnly.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            frmtoolTip.SetToolTip(lblSQLReadOnly, "Data from db will be loaded but not saved");
            // 
            // lblSQLType
            // 
            lblSQLType.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLType.Location = new System.Drawing.Point(3, 0);
            lblSQLType.Name = "lblSQLType";
            lblSQLType.Size = new System.Drawing.Size(154, 26);
            lblSQLType.TabIndex = 20;
            lblSQLType.Text = "Database Platform:";
            lblSQLType.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // txtSQLType
            // 
            txtSQLType.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLType.DropDownStyle = ComboBoxStyle.DropDownList;
            txtSQLType.FormattingEnabled = true;
            txtSQLType.IntegralHeight = false;
            txtSQLType.Items.AddRange(new object[] { "MSSQL - developed by Microsoft", "MySQL - developed by Oracle" });
            txtSQLType.Location = new System.Drawing.Point(163, 3);
            txtSQLType.Name = "txtSQLType";
            txtSQLType.Size = new System.Drawing.Size(292, 23);
            txtSQLType.TabIndex = 21;
            // 
            // lblSQLServer
            // 
            lblSQLServer.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLServer.Location = new System.Drawing.Point(3, 26);
            lblSQLServer.Name = "lblSQLServer";
            lblSQLServer.Size = new System.Drawing.Size(154, 26);
            lblSQLServer.TabIndex = 3;
            lblSQLServer.Text = "Server name or IP:";
            lblSQLServer.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // lblSQLUsername
            // 
            lblSQLUsername.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLUsername.Location = new System.Drawing.Point(3, 104);
            lblSQLUsername.Name = "lblSQLUsername";
            lblSQLUsername.Size = new System.Drawing.Size(154, 26);
            lblSQLUsername.TabIndex = 7;
            lblSQLUsername.Text = "Username:";
            lblSQLUsername.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // lblSQLPassword
            // 
            lblSQLPassword.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLPassword.Location = new System.Drawing.Point(3, 130);
            lblSQLPassword.Name = "lblSQLPassword";
            lblSQLPassword.Size = new System.Drawing.Size(154, 26);
            lblSQLPassword.TabIndex = 9;
            lblSQLPassword.Text = "Password:";
            lblSQLPassword.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // txtSQLServer
            // 
            txtSQLServer.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtSQLServer.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLServer.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtSQLServer.Location = new System.Drawing.Point(163, 29);
            txtSQLServer.Name = "txtSQLServer";
            txtSQLServer.Size = new System.Drawing.Size(466, 22);
            txtSQLServer.TabIndex = 4;
            // 
            // txtSQLPassword
            // 
            txtSQLPassword.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtSQLPassword.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLPassword.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtSQLPassword.Location = new System.Drawing.Point(163, 133);
            txtSQLPassword.Name = "txtSQLPassword";
            txtSQLPassword.Size = new System.Drawing.Size(466, 22);
            txtSQLPassword.TabIndex = 10;
            txtSQLPassword.UseSystemPasswordChar = true;
            // 
            // txtSQLUsername
            // 
            txtSQLUsername.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtSQLUsername.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLUsername.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtSQLUsername.Location = new System.Drawing.Point(163, 107);
            txtSQLUsername.Name = "txtSQLUsername";
            txtSQLUsername.Size = new System.Drawing.Size(466, 22);
            txtSQLUsername.TabIndex = 8;
            // 
            // tabPage2
            // 
            tabPage2.Controls.Add(tableLayoutPanel2);
            tabPage2.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
            tabPage2.Location = new System.Drawing.Point(4, 22);
            tabPage2.Name = "tabPage2";
            tabPage2.Padding = new System.Windows.Forms.Padding(12);
            tabPage2.Size = new System.Drawing.Size(624, 251);
            tabPage2.TabIndex = 1;
            tabPage2.Text = "Connection Properties";
            tabPage2.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel2
            // 
            tableLayoutPanel2.ColumnCount = 2;
            tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 190F));
            tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tableLayoutPanel2.Controls.Add(txtSQLDatabaseName, 1, 0);
            tableLayoutPanel2.Controls.Add(lblSQLDatabaseName, 0, 0);
            tableLayoutPanel2.Controls.Add(numSQLCommandTimeout, 1, 4);
            tableLayoutPanel2.Controls.Add(numSQLConnectTimeout, 1, 3);
            tableLayoutPanel2.Controls.Add(huherkoLabel19, 0, 2);
            tableLayoutPanel2.Controls.Add(cboSQLNetworkProtocol, 1, 1);
            tableLayoutPanel2.Controls.Add(huherkoLabel18, 0, 1);
            tableLayoutPanel2.Controls.Add(huherkoLabel1, 0, 3);
            tableLayoutPanel2.Controls.Add(huherkoLabel9, 0, 4);
            tableLayoutPanel2.Controls.Add(numSQLPacketSize, 1, 2);
            tableLayoutPanel2.Dock = System.Windows.Forms.DockStyle.Fill;
            tableLayoutPanel2.Location = new System.Drawing.Point(12, 12);
            tableLayoutPanel2.Name = "tableLayoutPanel2";
            tableLayoutPanel2.RowCount = 5;
            tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel2.Size = new System.Drawing.Size(600, 227);
            tableLayoutPanel2.TabIndex = 23;
            // 
            // txtSQLDatabaseName
            // 
            txtSQLDatabaseName.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtSQLDatabaseName.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLDatabaseName.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtSQLDatabaseName.Location = new System.Drawing.Point(163, 3);
            txtSQLDatabaseName.Name = "txtSQLDatabaseName";
            txtSQLDatabaseName.Size = new System.Drawing.Size(466, 22);
            txtSQLDatabaseName.TabIndex = 32;
            // 
            // lblSQLDatabaseName
            // 
            lblSQLDatabaseName.Dock = System.Windows.Forms.DockStyle.Fill;
            lblSQLDatabaseName.Location = new System.Drawing.Point(3, 0);
            lblSQLDatabaseName.Name = "lblSQLDatabaseName";
            lblSQLDatabaseName.Size = new System.Drawing.Size(154, 26);
            lblSQLDatabaseName.TabIndex = 31;
            lblSQLDatabaseName.Text = "Database name:";
            lblSQLDatabaseName.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // numSQLCommandTimeout
            // 
            numSQLCommandTimeout.Anchor = System.Windows.Forms.AnchorStyles.Left;
            numSQLCommandTimeout.Location = new System.Drawing.Point(193, 133);
            numSQLCommandTimeout.Maximum = new decimal(new int[] { 65534, 0, 0, 0 });
            numSQLCommandTimeout.Name = "numSQLCommandTimeout";
            numSQLCommandTimeout.Size = new System.Drawing.Size(140, 22);
            numSQLCommandTimeout.TabIndex = 30;
            // 
            // numSQLConnectTimeout
            // 
            numSQLConnectTimeout.Anchor = System.Windows.Forms.AnchorStyles.Left;
            numSQLConnectTimeout.Location = new System.Drawing.Point(193, 101);
            numSQLConnectTimeout.Maximum = new decimal(new int[] { 65534, 0, 0, 0 });
            numSQLConnectTimeout.Name = "numSQLConnectTimeout";
            numSQLConnectTimeout.Size = new System.Drawing.Size(140, 22);
            numSQLConnectTimeout.TabIndex = 29;
            // 
            // huherkoLabel19
            // 
            huherkoLabel19.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel19.Location = new System.Drawing.Point(3, 52);
            huherkoLabel19.Name = "huherkoLabel19";
            huherkoLabel19.Size = new System.Drawing.Size(154, 26);
            huherkoLabel19.TabIndex = 27;
            huherkoLabel19.Text = "Network packet size (bytes):";
            huherkoLabel19.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // cboSQLNetworkProtocol
            // 
            cboSQLNetworkProtocol.Dock = System.Windows.Forms.DockStyle.Fill;
            cboSQLNetworkProtocol.DropDownStyle = ComboBoxStyle.DropDownList;
            cboSQLNetworkProtocol.FormattingEnabled = true;
            cboSQLNetworkProtocol.IntegralHeight = false;
            cboSQLNetworkProtocol.Items.AddRange(new object[] { "<default>", "Named Pipes", "Shared Memory", "TCP/IP" });
            cboSQLNetworkProtocol.Location = new System.Drawing.Point(193, 35);
            cboSQLNetworkProtocol.Name = "cboSQLNetworkProtocol";
            cboSQLNetworkProtocol.Size = new System.Drawing.Size(404, 23);
            cboSQLNetworkProtocol.TabIndex = 26;
            // 
            // huherkoLabel18
            // 
            huherkoLabel18.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel18.Location = new System.Drawing.Point(3, 26);
            huherkoLabel18.Name = "huherkoLabel18";
            huherkoLabel18.Size = new System.Drawing.Size(154, 26);
            huherkoLabel18.TabIndex = 25;
            huherkoLabel18.Text = "Network protocol:";
            huherkoLabel18.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel1
            // 
            huherkoLabel1.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel1.Location = new System.Drawing.Point(3, 78);
            huherkoLabel1.Name = "huherkoLabel1";
            huherkoLabel1.Size = new System.Drawing.Size(154, 26);
            huherkoLabel1.TabIndex = 23;
            huherkoLabel1.Text = "Connection time-out (s):";
            huherkoLabel1.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel9
            // 
            huherkoLabel9.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel9.Location = new System.Drawing.Point(3, 104);
            huherkoLabel9.Name = "huherkoLabel9";
            huherkoLabel9.Size = new System.Drawing.Size(154, 26);
            huherkoLabel9.TabIndex = 7;
            huherkoLabel9.Text = "Execution time-out (s):";
            huherkoLabel9.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // numSQLPacketSize
            // 
            numSQLPacketSize.Anchor = System.Windows.Forms.AnchorStyles.Left;
            numSQLPacketSize.Location = new System.Drawing.Point(193, 69);
            numSQLPacketSize.Maximum = new decimal(new int[] { 32767, 0, 0, 0 });
            numSQLPacketSize.Name = "numSQLPacketSize";
            numSQLPacketSize.Size = new System.Drawing.Size(140, 22);
            numSQLPacketSize.TabIndex = 28;
            // 
            // tabPage3
            // 
            tabPage3.Controls.Add(tableLayoutPanel3);
            tabPage3.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
            tabPage3.Location = new System.Drawing.Point(4, 22);
            tabPage3.Name = "tabPage3";
            tabPage3.Padding = new System.Windows.Forms.Padding(12);
            tabPage3.Size = new System.Drawing.Size(624, 251);
            tabPage3.TabIndex = 2;
            tabPage3.Text = "Security";
            tabPage3.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel3
            // 
            tableLayoutPanel3.AutoScroll = true;
            tableLayoutPanel3.ColumnCount = 2;
            tableLayoutPanel3.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 190F));
            tableLayoutPanel3.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tableLayoutPanel3.Controls.Add(chkSQLTrustServerCertificate, 1, 7);
            tableLayoutPanel3.Controls.Add(huherkoLabel7, 0, 7);
            tableLayoutPanel3.Controls.Add(txtSQLHostNameInCertificate, 1, 6);
            tableLayoutPanel3.Controls.Add(huherkoLabel3, 0, 6);
            tableLayoutPanel3.Controls.Add(cboSQLEncryption, 1, 5);
            tableLayoutPanel3.Controls.Add(chkSQLMars, 1, 4);
            tableLayoutPanel3.Controls.Add(chkSQLSecureEnclaves, 1, 1);
            tableLayoutPanel3.Controls.Add(chkSQLAlwaysEncrypted, 1, 0);
            tableLayoutPanel3.Controls.Add(cboSQLAttestationProtocol, 1, 2);
            tableLayoutPanel3.Controls.Add(huherkoLabel11, 0, 2);
            tableLayoutPanel3.Controls.Add(huherkoLabel12, 0, 5);
            tableLayoutPanel3.Controls.Add(huherkoLabel13, 0, 0);
            tableLayoutPanel3.Controls.Add(huherkoLabel14, 0, 1);
            tableLayoutPanel3.Controls.Add(huherkoLabel16, 0, 3);
            tableLayoutPanel3.Controls.Add(huherkoLabel17, 0, 4);
            tableLayoutPanel3.Controls.Add(txtSQLAttestationUrl, 1, 3);
            tableLayoutPanel3.Dock = System.Windows.Forms.DockStyle.Fill;
            tableLayoutPanel3.Location = new System.Drawing.Point(12, 12);
            tableLayoutPanel3.Name = "tableLayoutPanel3";
            tableLayoutPanel3.RowCount = 8;
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel3.Size = new System.Drawing.Size(600, 227);
            tableLayoutPanel3.TabIndex = 23;
            // 
            // chkSQLTrustServerCertificate
            // 
            chkSQLTrustServerCertificate._mice = HuherkoCheckBox.MouseState.OUT;
            chkSQLTrustServerCertificate.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left;
            chkSQLTrustServerCertificate.AutoSize = true;
            chkSQLTrustServerCertificate.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkSQLTrustServerCertificate.Location = new System.Drawing.Point(163, 211);
            chkSQLTrustServerCertificate.Name = "chkSQLTrustServerCertificate";
            chkSQLTrustServerCertificate.Size = new System.Drawing.Size(15, 20);
            chkSQLTrustServerCertificate.TabIndex = 33;
            chkSQLTrustServerCertificate.UseVisualStyleBackColor = true;
            // 
            // huherkoLabel7
            // 
            huherkoLabel7.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel7.Location = new System.Drawing.Point(3, 208);
            huherkoLabel7.Name = "huherkoLabel7";
            huherkoLabel7.Size = new System.Drawing.Size(154, 26);
            huherkoLabel7.TabIndex = 32;
            huherkoLabel7.Text = "Trust server certificate:";
            huherkoLabel7.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // txtSQLHostNameInCertificate
            // 
            txtSQLHostNameInCertificate.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtSQLHostNameInCertificate.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLHostNameInCertificate.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtSQLHostNameInCertificate.Location = new System.Drawing.Point(193, 227);
            txtSQLHostNameInCertificate.Name = "txtSQLHostNameInCertificate";
            txtSQLHostNameInCertificate.Size = new System.Drawing.Size(404, 22);
            txtSQLHostNameInCertificate.TabIndex = 31;
            // 
            // huherkoLabel3
            // 
            huherkoLabel3.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel3.Location = new System.Drawing.Point(3, 182);
            huherkoLabel3.Name = "huherkoLabel3";
            huherkoLabel3.Size = new System.Drawing.Size(154, 26);
            huherkoLabel3.TabIndex = 30;
            huherkoLabel3.Text = "Host name in certificate:";
            huherkoLabel3.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // cboSQLEncryption
            // 
            cboSQLEncryption.Dock = System.Windows.Forms.DockStyle.Fill;
            cboSQLEncryption.DropDownStyle = ComboBoxStyle.DropDownList;
            cboSQLEncryption.FormattingEnabled = true;
            cboSQLEncryption.IntegralHeight = false;
            cboSQLEncryption.Items.AddRange(new object[] { "<default>", "Optional", "Mandatory", "Strict (SQL Server 2022 and Azure SQL)" });
            cboSQLEncryption.Location = new System.Drawing.Point(193, 195);
            cboSQLEncryption.Name = "cboSQLEncryption";
            cboSQLEncryption.Size = new System.Drawing.Size(404, 23);
            cboSQLEncryption.TabIndex = 29;
            // 
            // chkSQLMars
            // 
            chkSQLMars._mice = HuherkoCheckBox.MouseState.OUT;
            chkSQLMars.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left;
            chkSQLMars.AutoSize = true;
            chkSQLMars.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkSQLMars.Location = new System.Drawing.Point(163, 133);
            chkSQLMars.Name = "chkSQLMars";
            chkSQLMars.Size = new System.Drawing.Size(15, 20);
            chkSQLMars.TabIndex = 27;
            chkSQLMars.UseVisualStyleBackColor = true;
            // 
            // chkSQLSecureEnclaves
            // 
            chkSQLSecureEnclaves._mice = HuherkoCheckBox.MouseState.OUT;
            chkSQLSecureEnclaves.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left;
            chkSQLSecureEnclaves.AutoSize = true;
            chkSQLSecureEnclaves.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkSQLSecureEnclaves.Location = new System.Drawing.Point(163, 29);
            chkSQLSecureEnclaves.Name = "chkSQLSecureEnclaves";
            chkSQLSecureEnclaves.Size = new System.Drawing.Size(15, 20);
            chkSQLSecureEnclaves.TabIndex = 26;
            chkSQLSecureEnclaves.UseVisualStyleBackColor = true;
            // 
            // chkSQLAlwaysEncrypted
            // 
            chkSQLAlwaysEncrypted._mice = HuherkoCheckBox.MouseState.OUT;
            chkSQLAlwaysEncrypted.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left;
            chkSQLAlwaysEncrypted.AutoSize = true;
            chkSQLAlwaysEncrypted.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkSQLAlwaysEncrypted.Location = new System.Drawing.Point(163, 3);
            chkSQLAlwaysEncrypted.Name = "chkSQLAlwaysEncrypted";
            chkSQLAlwaysEncrypted.Size = new System.Drawing.Size(15, 20);
            chkSQLAlwaysEncrypted.TabIndex = 25;
            chkSQLAlwaysEncrypted.UseVisualStyleBackColor = true;
            // 
            // cboSQLAttestationProtocol
            // 
            cboSQLAttestationProtocol.Dock = System.Windows.Forms.DockStyle.Fill;
            cboSQLAttestationProtocol.DropDownStyle = ComboBoxStyle.DropDownList;
            cboSQLAttestationProtocol.FormattingEnabled = true;
            cboSQLAttestationProtocol.IntegralHeight = false;
            cboSQLAttestationProtocol.Items.AddRange(new object[] { "None", "Host Guardian Service", "Microsoft Azure Attestation" });
            cboSQLAttestationProtocol.Location = new System.Drawing.Point(193, 99);
            cboSQLAttestationProtocol.Name = "cboSQLAttestationProtocol";
            cboSQLAttestationProtocol.Size = new System.Drawing.Size(404, 23);
            cboSQLAttestationProtocol.TabIndex = 24;
            // 
            // huherkoLabel11
            // 
            huherkoLabel11.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel11.Location = new System.Drawing.Point(3, 78);
            huherkoLabel11.Name = "huherkoLabel11";
            huherkoLabel11.Size = new System.Drawing.Size(154, 26);
            huherkoLabel11.TabIndex = 23;
            huherkoLabel11.Text = "Protocol:";
            huherkoLabel11.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel12
            // 
            huherkoLabel12.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel12.Location = new System.Drawing.Point(3, 156);
            huherkoLabel12.Name = "huherkoLabel12";
            huherkoLabel12.Size = new System.Drawing.Size(154, 26);
            huherkoLabel12.TabIndex = 22;
            huherkoLabel12.Text = "Encryption:";
            huherkoLabel12.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel13
            // 
            huherkoLabel13.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel13.Location = new System.Drawing.Point(3, 0);
            huherkoLabel13.Name = "huherkoLabel13";
            huherkoLabel13.Size = new System.Drawing.Size(154, 26);
            huherkoLabel13.TabIndex = 20;
            huherkoLabel13.Text = "Enable Always Encrypted:";
            huherkoLabel13.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel14
            // 
            huherkoLabel14.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel14.Location = new System.Drawing.Point(3, 26);
            huherkoLabel14.Name = "huherkoLabel14";
            huherkoLabel14.Size = new System.Drawing.Size(154, 26);
            huherkoLabel14.TabIndex = 3;
            huherkoLabel14.Text = "Enable secure enclaves:";
            huherkoLabel14.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel16
            // 
            huherkoLabel16.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel16.Location = new System.Drawing.Point(3, 104);
            huherkoLabel16.Name = "huherkoLabel16";
            huherkoLabel16.Size = new System.Drawing.Size(154, 26);
            huherkoLabel16.TabIndex = 7;
            huherkoLabel16.Text = "URL:";
            huherkoLabel16.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel17
            // 
            huherkoLabel17.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel17.Location = new System.Drawing.Point(3, 130);
            huherkoLabel17.Name = "huherkoLabel17";
            huherkoLabel17.Size = new System.Drawing.Size(154, 26);
            huherkoLabel17.TabIndex = 9;
            huherkoLabel17.Text = "Enable MARS:";
            huherkoLabel17.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // txtSQLAttestationUrl
            // 
            txtSQLAttestationUrl.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtSQLAttestationUrl.Dock = System.Windows.Forms.DockStyle.Fill;
            txtSQLAttestationUrl.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtSQLAttestationUrl.Location = new System.Drawing.Point(193, 131);
            txtSQLAttestationUrl.Name = "txtSQLAttestationUrl";
            txtSQLAttestationUrl.Size = new System.Drawing.Size(404, 22);
            txtSQLAttestationUrl.TabIndex = 8;
            // 
            // tabPage4
            // 
            tabPage4.Controls.Add(tableLayoutPanel4);
            tabPage4.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 0);
            tabPage4.Location = new System.Drawing.Point(4, 22);
            tabPage4.Name = "tabPage4";
            tabPage4.Padding = new System.Windows.Forms.Padding(12);
            tabPage4.Size = new System.Drawing.Size(624, 251);
            tabPage4.TabIndex = 3;
            tabPage4.Text = "Setup";
            tabPage4.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel4
            // 
            tableLayoutPanel4.ColumnCount = 3;
            tableLayoutPanel4.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 190F));
            tableLayoutPanel4.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tableLayoutPanel4.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 20F));
            tableLayoutPanel4.Controls.Add(DCMSetuptxtmandatory4, 2, 3);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtmandatory3, 2, 2);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtmandatory2, 2, 1);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtuserpwd, 1, 5);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtuser, 1, 4);
            tableLayoutPanel4.Controls.Add(DCMSetuplbluserpwd, 0, 5);
            tableLayoutPanel4.Controls.Add(DCMSetuplbluser, 0, 4);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtdbname, 1, 3);
            tableLayoutPanel4.Controls.Add(DCMSetuplbldbname, 0, 3);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtadmpwd, 1, 2);
            tableLayoutPanel4.Controls.Add(DCMSetuplbladminpwd, 0, 2);
            tableLayoutPanel4.Controls.Add(DCMSetuptxtadmuser, 1, 1);
            tableLayoutPanel4.Controls.Add(DCMSetupRdBtnC, 1, 0);
            tableLayoutPanel4.Controls.Add(DCMSetupRdBtnV, 0, 0);
            tableLayoutPanel4.Controls.Add(DCMSetuplbladminuser, 0, 1);
            tableLayoutPanel4.Controls.Add(btnRunSetup, 1, 6);
            tableLayoutPanel4.Dock = System.Windows.Forms.DockStyle.Fill;
            tableLayoutPanel4.Location = new System.Drawing.Point(12, 12);
            tableLayoutPanel4.Name = "tableLayoutPanel4";
            tableLayoutPanel4.RowCount = 7;
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            tableLayoutPanel4.Size = new System.Drawing.Size(600, 227);
            tableLayoutPanel4.TabIndex = 0;
            // 
            // DCMSetuptxtmandatory4
            // 
            DCMSetuptxtmandatory4.Anchor = System.Windows.Forms.AnchorStyles.None;
            DCMSetuptxtmandatory4.AutoSize = true;
            DCMSetuptxtmandatory4.Font = new System.Drawing.Font("Segoe UI", 9.75F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 204);
            DCMSetuptxtmandatory4.Location = new System.Drawing.Point(435, 126);
            DCMSetuptxtmandatory4.Name = "DCMSetuptxtmandatory4";
            DCMSetuptxtmandatory4.Size = new System.Drawing.Size(14, 17);
            DCMSetuptxtmandatory4.TabIndex = 44;
            DCMSetuptxtmandatory4.Text = "*";
            // 
            // DCMSetuptxtmandatory3
            // 
            DCMSetuptxtmandatory3.Anchor = System.Windows.Forms.AnchorStyles.None;
            DCMSetuptxtmandatory3.AutoSize = true;
            DCMSetuptxtmandatory3.Font = new System.Drawing.Font("Segoe UI", 9.75F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 204);
            DCMSetuptxtmandatory3.Location = new System.Drawing.Point(435, 96);
            DCMSetuptxtmandatory3.Name = "DCMSetuptxtmandatory3";
            DCMSetuptxtmandatory3.Size = new System.Drawing.Size(14, 17);
            DCMSetuptxtmandatory3.TabIndex = 43;
            DCMSetuptxtmandatory3.Text = "*";
            // 
            // DCMSetuptxtmandatory2
            // 
            DCMSetuptxtmandatory2.Anchor = System.Windows.Forms.AnchorStyles.None;
            DCMSetuptxtmandatory2.AutoSize = true;
            DCMSetuptxtmandatory2.Font = new System.Drawing.Font("Segoe UI", 9.75F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 204);
            DCMSetuptxtmandatory2.Location = new System.Drawing.Point(435, 66);
            DCMSetuptxtmandatory2.Name = "DCMSetuptxtmandatory2";
            DCMSetuptxtmandatory2.Size = new System.Drawing.Size(14, 17);
            DCMSetuptxtmandatory2.TabIndex = 42;
            DCMSetuptxtmandatory2.Text = "*";
            // 
            // DCMSetuptxtuserpwd
            // 
            DCMSetuptxtuserpwd.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            DCMSetuptxtuserpwd.Dock = System.Windows.Forms.DockStyle.Fill;
            DCMSetuptxtuserpwd.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            DCMSetuptxtuserpwd.Location = new System.Drawing.Point(193, 195);
            DCMSetuptxtuserpwd.Name = "DCMSetuptxtuserpwd";
            DCMSetuptxtuserpwd.Size = new System.Drawing.Size(384, 22);
            DCMSetuptxtuserpwd.TabIndex = 38;
            frmtoolTip.SetToolTip(DCMSetuptxtuserpwd, "If provided will be saved");
            DCMSetuptxtuserpwd.UseSystemPasswordChar = true;
            DCMSetuptxtuserpwd.Visible = false;
            // 
            // DCMSetuptxtuser
            // 
            DCMSetuptxtuser.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            DCMSetuptxtuser.Dock = System.Windows.Forms.DockStyle.Fill;
            DCMSetuptxtuser.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            DCMSetuptxtuser.Location = new System.Drawing.Point(193, 163);
            DCMSetuptxtuser.Name = "DCMSetuptxtuser";
            DCMSetuptxtuser.Size = new System.Drawing.Size(384, 22);
            DCMSetuptxtuser.TabIndex = 37;
            frmtoolTip.SetToolTip(DCMSetuptxtuser, "If provided will be saved and grant write permissions to db");
            DCMSetuptxtuser.Visible = false;
            // 
            // DCMSetuplbluserpwd
            // 
            DCMSetuplbluserpwd.Anchor = System.Windows.Forms.AnchorStyles.Right;
            DCMSetuplbluserpwd.AutoSize = true;
            DCMSetuplbluserpwd.Location = new System.Drawing.Point(111, 188);
            DCMSetuplbluserpwd.Name = "DCMSetuplbluserpwd";
            DCMSetuplbluserpwd.Size = new System.Drawing.Size(102, 13);
            DCMSetuplbluserpwd.TabIndex = 36;
            DCMSetuplbluserpwd.Text = "db user password:";
            DCMSetuplbluserpwd.Visible = false;
            // 
            // DCMSetuplbluser
            // 
            DCMSetuplbluser.Anchor = System.Windows.Forms.AnchorStyles.Right;
            DCMSetuplbluser.AutoSize = true;
            DCMSetuplbluser.Location = new System.Drawing.Point(164, 158);
            DCMSetuplbluser.Name = "DCMSetuplbluser";
            DCMSetuplbluser.Size = new System.Drawing.Size(49, 13);
            DCMSetuplbluser.TabIndex = 34;
            DCMSetuplbluser.Text = "db user:";
            frmtoolTip.SetToolTip(DCMSetuplbluser, "With write permissions");
            DCMSetuplbluser.Visible = false;
            // 
            // DCMSetuptxtdbname
            // 
            DCMSetuptxtdbname.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            DCMSetuptxtdbname.Dock = System.Windows.Forms.DockStyle.Fill;
            DCMSetuptxtdbname.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            DCMSetuptxtdbname.Location = new System.Drawing.Point(193, 131);
            DCMSetuptxtdbname.Name = "DCMSetuptxtdbname";
            DCMSetuptxtdbname.Size = new System.Drawing.Size(384, 22);
            DCMSetuptxtdbname.TabIndex = 33;
            // 
            // DCMSetuplbldbname
            // 
            DCMSetuplbldbname.Anchor = System.Windows.Forms.AnchorStyles.Right;
            DCMSetuplbldbname.AutoSize = true;
            DCMSetuplbldbname.Location = new System.Drawing.Point(123, 128);
            DCMSetuplbldbname.Name = "DCMSetuplbldbname";
            DCMSetuplbldbname.Size = new System.Drawing.Size(90, 13);
            DCMSetuplbldbname.TabIndex = 14;
            DCMSetuplbldbname.Text = "Database name:";
            // 
            // DCMSetuptxtadmpwd
            // 
            DCMSetuptxtadmpwd.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            DCMSetuptxtadmpwd.Dock = System.Windows.Forms.DockStyle.Fill;
            DCMSetuptxtadmpwd.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            DCMSetuptxtadmpwd.Location = new System.Drawing.Point(193, 99);
            DCMSetuptxtadmpwd.Name = "DCMSetuptxtadmpwd";
            DCMSetuptxtadmpwd.Size = new System.Drawing.Size(384, 22);
            DCMSetuptxtadmpwd.TabIndex = 13;
            frmtoolTip.SetToolTip(DCMSetuptxtadmpwd, "Will be used but not saved");
            DCMSetuptxtadmpwd.UseSystemPasswordChar = true;
            // 
            // DCMSetuplbladminpwd
            // 
            DCMSetuplbladminpwd.Anchor = System.Windows.Forms.AnchorStyles.Right;
            DCMSetuplbladminpwd.AutoSize = true;
            DCMSetuplbladminpwd.Location = new System.Drawing.Point(100, 98);
            DCMSetuplbladminpwd.Name = "DCMSetuplbladminpwd";
            DCMSetuplbladminpwd.Size = new System.Drawing.Size(113, 13);
            DCMSetuplbladminpwd.TabIndex = 12;
            DCMSetuplbladminpwd.Text = "db admin password:";
            // 
            // DCMSetuptxtadmuser
            // 
            DCMSetuptxtadmuser.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            DCMSetuptxtadmuser.Dock = System.Windows.Forms.DockStyle.Fill;
            DCMSetuptxtadmuser.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            DCMSetuptxtadmuser.Location = new System.Drawing.Point(193, 67);
            DCMSetuptxtadmuser.Name = "DCMSetuptxtadmuser";
            DCMSetuptxtadmuser.Size = new System.Drawing.Size(384, 22);
            DCMSetuptxtadmuser.TabIndex = 11;
            frmtoolTip.SetToolTip(DCMSetuptxtadmuser, "Will be used but not saved");
            // 
            // DCMSetupRdBtnC
            // 
            DCMSetupRdBtnC.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left;
            DCMSetupRdBtnC.AutoSize = true;
            DCMSetupRdBtnC.Location = new System.Drawing.Point(219, 3);
            DCMSetupRdBtnC.Name = "DCMSetupRdBtnC";
            DCMSetupRdBtnC.Size = new System.Drawing.Size(136, 24);
            DCMSetupRdBtnC.TabIndex = 1;
            DCMSetupRdBtnC.TabStop = true;
            DCMSetupRdBtnC.Text = "Create table structure";
            DCMSetupRdBtnC.UseVisualStyleBackColor = true;
            DCMSetupRdBtnC.CheckedChanged += DCMSetupRdBtnC_CheckedChanged;
            // 
            // DCMSetupRdBtnV
            // 
            DCMSetupRdBtnV.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            DCMSetupRdBtnV.AutoSize = true;
            DCMSetupRdBtnV.Checked = true;
            DCMSetupRdBtnV.Location = new System.Drawing.Point(81, 3);
            DCMSetupRdBtnV.Name = "DCMSetupRdBtnV";
            DCMSetupRdBtnV.Size = new System.Drawing.Size(132, 24);
            DCMSetupRdBtnV.TabIndex = 0;
            DCMSetupRdBtnV.TabStop = true;
            DCMSetupRdBtnV.Text = "Verify table structure";
            DCMSetupRdBtnV.UseVisualStyleBackColor = true;
            DCMSetupRdBtnV.CheckedChanged += DCMSetupRdBtnV_CheckedChanged;
            // 
            // DCMSetuplbladminuser
            // 
            DCMSetuplbladminuser.Anchor = System.Windows.Forms.AnchorStyles.Right;
            DCMSetuplbladminuser.AutoSize = true;
            DCMSetuplbladminuser.Location = new System.Drawing.Point(127, 68);
            DCMSetuplbladminuser.Name = "DCMSetuplbladminuser";
            DCMSetuplbladminuser.Size = new System.Drawing.Size(86, 13);
            DCMSetuplbladminuser.TabIndex = 4;
            DCMSetuplbladminuser.Text = "db admin User:";
            frmtoolTip.SetToolTip(DCMSetuplbladminuser, "With write permissions");
            // 
            // btnRunSetup
            // 
            btnRunSetup._mice = HuherkoButton.MouseState.OUT;
            btnRunSetup.Anchor = System.Windows.Forms.AnchorStyles.Left;
            btnRunSetup.Location = new System.Drawing.Point(193, 195);
            btnRunSetup.Name = "btnRunSetup";
            btnRunSetup.Size = new System.Drawing.Size(140, 25);
            btnRunSetup.TabIndex = 42;
            btnRunSetup.Text = "Run";
            btnRunSetup.UseVisualStyleBackColor = true;
            btnRunSetup.Click += btnRunSetup_Click;
            // 
            // imgConnectionStatus
            // 
            imgConnectionStatus.Image = Properties.Resources.F1Help_16x;
            imgConnectionStatus.Location = new System.Drawing.Point(12, 113);
            imgConnectionStatus.Name = "imgConnectionStatus";
            imgConnectionStatus.Size = new System.Drawing.Size(16, 16);
            imgConnectionStatus.SizeMode = System.Windows.Forms.PictureBoxSizeMode.AutoSize;
            imgConnectionStatus.TabIndex = 32;
            imgConnectionStatus.TabStop = false;
            // 
            // lblTestConnectionResults
            // 
            lblTestConnectionResults.Location = new System.Drawing.Point(34, 113);
            lblTestConnectionResults.Name = "lblTestConnectionResults";
            lblTestConnectionResults.Size = new System.Drawing.Size(370, 45);
            lblTestConnectionResults.TabIndex = 31;
            lblTestConnectionResults.Text = "Test connection details";
            // 
            // btnTestConnection
            // 
            btnTestConnection._mice = HuherkoButton.MouseState.OUT;
            btnTestConnection.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnTestConnection.Location = new System.Drawing.Point(413, 108);
            btnTestConnection.Name = "btnTestConnection";
            btnTestConnection.Size = new System.Drawing.Size(109, 25);
            btnTestConnection.TabIndex = 30;
            btnTestConnection.Text = "Test Connection";
            btnTestConnection.UseVisualStyleBackColor = true;
            btnTestConnection.Click += btnTestConnection_Click;
            // 
            // btnExpandOptions
            // 
            btnExpandOptions._mice = HuherkoButton.MouseState.OUT;
            btnExpandOptions.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnExpandOptions.Location = new System.Drawing.Point(535, 108);
            btnExpandOptions.Name = "btnExpandOptions";
            btnExpandOptions.Size = new System.Drawing.Size(109, 25);
            btnExpandOptions.TabIndex = 29;
            btnExpandOptions.Text = "Advanced >>";
            btnExpandOptions.UseVisualStyleBackColor = true;
            btnExpandOptions.Click += btnExpandOptions_Click;
            // 
            // btnPasswordEncryption
            // 
            btnPasswordEncryption._mice = HuherkoButton.MouseState.OUT;
            btnPasswordEncryption.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnPasswordEncryption.Location = new System.Drawing.Point(413, 139);
            btnPasswordEncryption.Name = "btnPasswordEncryption";
            btnPasswordEncryption.Size = new System.Drawing.Size(231, 25);
            btnPasswordEncryption.TabIndex = 34;
            btnPasswordEncryption.Text = "Password encryption...";
            btnPasswordEncryption.UseVisualStyleBackColor = true;
            btnPasswordEncryption.Click += btnPasswordEncryption_Click;
            // 
            // btnOldCopies
            // 
            btnOldCopies._mice = HuherkoButton.MouseState.OUT;
            btnOldCopies.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnOldCopies.Location = new System.Drawing.Point(413, 170);
            btnOldCopies.Name = "btnOldCopies";
            btnOldCopies.Size = new System.Drawing.Size(231, 25);
            btnOldCopies.TabIndex = 35;
            btnOldCopies.Text = "Old copies with passwords...";
            btnOldCopies.UseVisualStyleBackColor = true;
            btnOldCopies.Click += btnOldCopies_Click;
            // 
            // tableLayoutPanel1
            // 
            tableLayoutPanel1.ColumnCount = 2;
            tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 170F));
            tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tableLayoutPanel1.Controls.Add(huherkoTextBox2, 1, 0);
            tableLayoutPanel1.Controls.Add(huherkoLabel4, 0, 0);
            tableLayoutPanel1.Controls.Add(huherkoLabel5, 0, 1);
            tableLayoutPanel1.Controls.Add(huherkoTextBox1, 1, 1);
            tableLayoutPanel1.Controls.Add(huherkoLabel6, 0, 2);
            tableLayoutPanel1.Controls.Add(huherkoTextBox4, 1, 2);
            tableLayoutPanel1.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            tableLayoutPanel1.Enabled = false;
            tableLayoutPanel1.Location = new System.Drawing.Point(12, 12);
            tableLayoutPanel1.Margin = new System.Windows.Forms.Padding(0, 0, 0, 8);
            tableLayoutPanel1.Name = "tableLayoutPanel1";
            tableLayoutPanel1.RowCount = 3;
            tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            tableLayoutPanel1.Size = new System.Drawing.Size(632, 90);
            tableLayoutPanel1.TabIndex = 28;
            // 
            // huherkoTextBox2
            // 
            huherkoTextBox2.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            huherkoTextBox2.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoTextBox2.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            huherkoTextBox2.Location = new System.Drawing.Point(173, 3);
            huherkoTextBox2.Name = "huherkoTextBox2";
            huherkoTextBox2.Size = new System.Drawing.Size(456, 22);
            huherkoTextBox2.TabIndex = 24;
            // 
            // huherkoLabel4
            // 
            huherkoLabel4.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel4.Location = new System.Drawing.Point(3, 0);
            huherkoLabel4.Name = "huherkoLabel4";
            huherkoLabel4.Size = new System.Drawing.Size(154, 26);
            huherkoLabel4.TabIndex = 23;
            huherkoLabel4.Text = "Server name or IP:";
            huherkoLabel4.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoLabel5
            // 
            huherkoLabel5.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel5.Location = new System.Drawing.Point(3, 26);
            huherkoLabel5.Name = "huherkoLabel5";
            huherkoLabel5.Size = new System.Drawing.Size(154, 26);
            huherkoLabel5.TabIndex = 5;
            huherkoLabel5.Text = "Database name:";
            huherkoLabel5.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoTextBox1
            // 
            huherkoTextBox1.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            huherkoTextBox1.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoTextBox1.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            huherkoTextBox1.Location = new System.Drawing.Point(173, 33);
            huherkoTextBox1.Name = "huherkoTextBox1";
            huherkoTextBox1.Size = new System.Drawing.Size(456, 22);
            huherkoTextBox1.TabIndex = 6;
            // 
            // huherkoLabel6
            // 
            huherkoLabel6.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoLabel6.Location = new System.Drawing.Point(3, 52);
            huherkoLabel6.Name = "huherkoLabel6";
            huherkoLabel6.Size = new System.Drawing.Size(154, 26);
            huherkoLabel6.TabIndex = 7;
            huherkoLabel6.Text = "Username:";
            huherkoLabel6.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // huherkoTextBox4
            // 
            huherkoTextBox4.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            huherkoTextBox4.Dock = System.Windows.Forms.DockStyle.Fill;
            huherkoTextBox4.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            huherkoTextBox4.Location = new System.Drawing.Point(173, 63);
            huherkoTextBox4.Name = "huherkoTextBox4";
            huherkoTextBox4.Size = new System.Drawing.Size(456, 22);
            huherkoTextBox4.TabIndex = 8;
            // 
            // label1
            // 
            label1.Anchor = System.Windows.Forms.AnchorStyles.None;
            label1.BackColor = System.Drawing.SystemColors.ControlLight;
            label1.Font = new System.Drawing.Font("Segoe UI", 15.75F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point, 204);
            label1.ForeColor = System.Drawing.SystemColors.ControlText;
            label1.Location = new System.Drawing.Point(163, 69);
            label1.Margin = new System.Windows.Forms.Padding(10, 10, 3, 0);
            label1.Name = "label1";
            label1.Padding = new System.Windows.Forms.Padding(0, 2, 0, 0);
            label1.Size = new System.Drawing.Size(275, 46);
            label1.TabIndex = 27;
            label1.Text = "Our Prod DB";
            label1.Visible = false;
            // 
            // picboxLogo
            // 
            picboxLogo.BackColor = System.Drawing.SystemColors.Control;
            picboxLogo.Image = (System.Drawing.Image)resources.GetObject("picboxLogo.Image");
            picboxLogo.Location = new System.Drawing.Point(47, 39);
            picboxLogo.Margin = new System.Windows.Forms.Padding(10);
            picboxLogo.Name = "picboxLogo";
            picboxLogo.Padding = new System.Windows.Forms.Padding(5);
            picboxLogo.Size = new System.Drawing.Size(94, 76);
            picboxLogo.SizeMode = System.Windows.Forms.PictureBoxSizeMode.StretchImage;
            picboxLogo.TabIndex = 0;
            picboxLogo.TabStop = false;
            picboxLogo.Visible = false;
            picboxLogo.Visible = false;
            // 
            // chkUseSQLServer
            // 
            chkUseSQLServer.Dock = System.Windows.Forms.DockStyle.Top;
            chkUseSQLServer.Font = new System.Drawing.Font("Segoe UI", 10.5F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, 204);
            chkUseSQLServer.Location = new System.Drawing.Point(0, 46);
            chkUseSQLServer.Name = "chkUseSQLServer";
            chkUseSQLServer.Padding = new System.Windows.Forms.Padding(15, 4, 0, 4);
            chkUseSQLServer.Size = new System.Drawing.Size(656, 31);
            chkUseSQLServer.TabIndex = 34;
            chkUseSQLServer.Text = "Enable SQL Server Integration:";
            chkUseSQLServer.UseVisualStyleBackColor = true;
            chkUseSQLServer.CheckedChanged += chkUseSQLServer_CheckedChanged;
            // 
            // SqlServerPage
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            // Docked from the last added down: title, administrator notice, checkbox, server block
            Controls.Add(pnlServerBlock);
            Controls.Add(chkUseSQLServer);
            Controls.Add(lblRegistrySettingsUsedInfo);
            Controls.Add(lblSectionName);
            Margin = new System.Windows.Forms.Padding(4);
            Name = "SqlServerPage";
            Size = new System.Drawing.Size(656, 521);
            pnlServerBlock.ResumeLayout(false);
            pnlServerBlock.PerformLayout();
            tabCtrlSQL.ResumeLayout(false);
            tabPage1.ResumeLayout(false);
            pnlSQLCon.ResumeLayout(false);
            pnlSQLCon.PerformLayout();
            tabPage2.ResumeLayout(false);
            tableLayoutPanel2.ResumeLayout(false);
            tableLayoutPanel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numSQLCommandTimeout).EndInit();
            ((System.ComponentModel.ISupportInitialize)numSQLConnectTimeout).EndInit();
            ((System.ComponentModel.ISupportInitialize)numSQLPacketSize).EndInit();
            tabPage3.ResumeLayout(false);
            tableLayoutPanel3.ResumeLayout(false);
            tableLayoutPanel3.PerformLayout();
            tabPage4.ResumeLayout(false);
            tableLayoutPanel4.ResumeLayout(false);
            tableLayoutPanel4.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)imgConnectionStatus).EndInit();
            tableLayoutPanel1.ResumeLayout(false);
            tableLayoutPanel1.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)picboxLogo).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }
        internal System.Windows.Forms.Label lblRegistrySettingsUsedInfo;
        internal System.Windows.Forms.Label lblSectionName;
        private System.Windows.Forms.Panel pnlServerBlock;
        private System.Windows.Forms.PictureBox picboxLogo;
        internal System.Windows.Forms.Label label1;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel1;
        internal HuherkoLabel huherkoLabel5;
        internal HuherkoTextBox huherkoTextBox1;
        internal HuherkoLabel huherkoLabel6;
        internal HuherkoTextBox huherkoTextBox4;
        internal HuherkoTextBox huherkoTextBox2;
        internal HuherkoLabel huherkoLabel4;
        private HuherkoButton btnTestConnection;
        private HuherkoButton btnExpandOptions;
        private HuherkoButton btnPasswordEncryption;
        private HuherkoButton btnOldCopies;
        private System.Windows.Forms.TabControl tabCtrlSQL;
        private System.Windows.Forms.TabPage tabPage1;
        private System.Windows.Forms.TableLayoutPanel pnlSQLCon;
        private ComboBox txtSQLAuthType;
        internal HuherkoLabel lblSQLAuthType;
        internal HuherkoLabel lblSQLType;
        private ComboBox txtSQLType;
        internal HuherkoLabel lblSQLServer;
        internal HuherkoLabel lblSQLUsername;
        internal HuherkoLabel lblSQLPassword;
        internal HuherkoTextBox txtSQLServer;
        internal HuherkoTextBox txtSQLPassword;
        internal HuherkoTextBox txtSQLUsername;
        private System.Windows.Forms.TabPage tabPage2;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel2;
        internal HuherkoLabel huherkoLabel1;
        internal HuherkoLabel huherkoLabel9;
        private System.Windows.Forms.TabPage tabPage3;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel3;
        private ComboBox cboSQLAttestationProtocol;
        internal HuherkoLabel huherkoLabel11;
        internal HuherkoLabel huherkoLabel16;
        internal HuherkoLabel huherkoLabel17;
        internal HuherkoTextBox txtSQLAttestationUrl;
        private System.Windows.Forms.TabPage tabPage4;
        private System.Windows.Forms.PictureBox imgConnectionStatus;
        private HuherkoLabel lblTestConnectionResults;
        internal HuherkoLabel huherkoLabel13;
        internal HuherkoLabel huherkoLabel14;
        private HuherkoCheckBox chkSQLSecureEnclaves;
        private HuherkoCheckBox chkSQLAlwaysEncrypted;
        private ComboBox cboSQLEncryption;
        private HuherkoCheckBox chkSQLMars;
        internal HuherkoLabel huherkoLabel12;
        private HuherkoCheckBox chkSQLTrustServerCertificate;
        internal HuherkoLabel huherkoLabel7;
        internal HuherkoTextBox txtSQLHostNameInCertificate;
        internal HuherkoLabel huherkoLabel3;
        private System.Windows.Forms.CheckBox chkSQLReadOnly;
        private System.Windows.Forms.CheckBox chkUseSQLServer;
        internal HuherkoLabel huherkoLabel19;
        private ComboBox cboSQLNetworkProtocol;
        internal HuherkoLabel huherkoLabel18;
        private System.Windows.Forms.NumericUpDown numSQLCommandTimeout;
        private System.Windows.Forms.NumericUpDown numSQLConnectTimeout;
        private System.Windows.Forms.NumericUpDown numSQLPacketSize;
        internal HuherkoTextBox txtSQLDatabaseName;
        internal HuherkoLabel lblSQLDatabaseName;
        internal HuherkoLabel lblSQLReadOnly;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel4;
        private System.Windows.Forms.RadioButton DCMSetupRdBtnC;
        private System.Windows.Forms.RadioButton DCMSetupRdBtnV;
        internal HuherkoTextBox DCMSetuptxtadmuser;
        private System.Windows.Forms.Label DCMSetuplbladminuser;
        internal HuherkoButton btnRunSetup;
        private System.Windows.Forms.ToolTip frmtoolTip;
        private System.ComponentModel.IContainer components;
        private System.Windows.Forms.Label DCMSetuplbladminpwd;
        internal HuherkoTextBox DCMSetuptxtadmpwd;
        internal HuherkoTextBox DCMSetuptxtdbname;
        private System.Windows.Forms.Label DCMSetuplbldbname;
        internal HuherkoTextBox DCMSetuptxtuserpwd;
        internal HuherkoTextBox DCMSetuptxtuser;
        private System.Windows.Forms.Label DCMSetuplbluserpwd;
        private System.Windows.Forms.Label DCMSetuplbluser;
        private System.Windows.Forms.Label DCMSetuptxtmandatory4;
        private System.Windows.Forms.Label DCMSetuptxtmandatory3;
        private System.Windows.Forms.Label DCMSetuptxtmandatory2;
    }
}
