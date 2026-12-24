

using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Forms.OptionsPages
{

    public sealed partial class NotificationsPage : OptionsPage
    {

        //UserControl overrides dispose to clean up the component list.
        [System.Diagnostics.DebuggerNonUserCode()]
        protected override void Dispose(bool disposing)
        {
            try
            {
                if (disposing && components != null)
                {
                    components.Dispose();
                }
            }
            finally
            {
                base.Dispose(disposing);
            }
        }

        //NOTE: The following procedure is required by the Windows Form Designer
        //It can be modified using the Windows Form Designer.
        //Do not modify it using the code editor.
        [System.Diagnostics.DebuggerStepThrough()]
        private void InitializeComponent()
        {
            labelSwitchToErrorsAndInfos = new HuherkoLabel();
            chkSwitchToMCInformation = new HuherkoCheckBox();
            chkSwitchToMCErrors = new HuherkoCheckBox();
            chkSwitchToMCWarnings = new HuherkoCheckBox();
            groupBoxNotifications = new HuherkoGroupBox();
            labelNotificationsShowTypes = new HuherkoLabel();
            chkShowErrorInMC = new HuherkoCheckBox();
            chkShowWarningInMC = new HuherkoCheckBox();
            chkShowInfoInMC = new HuherkoCheckBox();
            chkShowDebugInMC = new HuherkoCheckBox();
            groupBoxLogging = new HuherkoGroupBox();
            tblLogging = new System.Windows.Forms.TableLayoutPanel();
            chkLogDebugMsgs = new HuherkoCheckBox();
            chkLogInfoMsgs = new HuherkoCheckBox();
            chkLogWarningMsgs = new HuherkoCheckBox();
            chkLogErrorMsgs = new HuherkoCheckBox();
            chkLogToCurrentDir = new HuherkoCheckBox();
            buttonRestoreDefaultLogPath = new HuherkoButton();
            buttonOpenLogFile = new HuherkoButton();
            buttonSelectLogPath = new HuherkoButton();
            labelLogTheseMsgTypes = new HuherkoLabel();
            labelLogFilePath = new HuherkoLabel();
            textBoxLogPath = new HuherkoTextBox();
            saveFileDialogLogging = new System.Windows.Forms.SaveFileDialog();
            groupBoxSyslog = new HuherkoGroupBox();
            chkLogToSyslog = new HuherkoCheckBox();
            labelSyslogServer = new HuherkoLabel();
            textBoxSyslogServer = new HuherkoTextBox();
            labelSyslogPort = new HuherkoLabel();
            numericSyslogPort = new System.Windows.Forms.NumericUpDown();
            groupBoxPopups = new HuherkoGroupBox();
            tblPopups = new System.Windows.Forms.TableLayoutPanel();
            chkPopupDebug = new HuherkoCheckBox();
            chkPopupError = new HuherkoCheckBox();
            chkPopupInfo = new HuherkoCheckBox();
            chkPopupWarning = new HuherkoCheckBox();
            labelPopupShowTypes = new HuherkoLabel();
            lblRegistrySettingsUsedInfo = new System.Windows.Forms.Label();
            groupBoxNotifications.SuspendLayout();
            groupBoxLogging.SuspendLayout();
            tblLogging.SuspendLayout();
            groupBoxSyslog.SuspendLayout();
            groupBoxPopups.SuspendLayout();
            tblPopups.SuspendLayout();
            SuspendLayout();
            // 
            // labelSwitchToErrorsAndInfos
            // 
            labelSwitchToErrorsAndInfos.AutoSize = true;
            labelSwitchToErrorsAndInfos.Location = new System.Drawing.Point(177, 25);
            labelSwitchToErrorsAndInfos.Name = "labelSwitchToErrorsAndInfos";
            labelSwitchToErrorsAndInfos.Size = new System.Drawing.Size(176, 13);
            labelSwitchToErrorsAndInfos.TabIndex = 5;
            labelSwitchToErrorsAndInfos.Text = "Switch to Notifications panel on:";
            // 
            // chkSwitchToMCInformation
            // 
            chkSwitchToMCInformation._mice = HuherkoCheckBox.MouseState.OUT;
            chkSwitchToMCInformation.AutoSize = true;
            chkSwitchToMCInformation.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkSwitchToMCInformation.Location = new System.Drawing.Point(195, 64);
            chkSwitchToMCInformation.Name = "chkSwitchToMCInformation";
            chkSwitchToMCInformation.Size = new System.Drawing.Size(87, 17);
            chkSwitchToMCInformation.TabIndex = 6;
            chkSwitchToMCInformation.Text = "Information";
            chkSwitchToMCInformation.UseVisualStyleBackColor = true;
            // 
            // chkSwitchToMCErrors
            // 
            chkSwitchToMCErrors._mice = HuherkoCheckBox.MouseState.OUT;
            chkSwitchToMCErrors.AutoSize = true;
            chkSwitchToMCErrors.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkSwitchToMCErrors.Location = new System.Drawing.Point(195, 110);
            chkSwitchToMCErrors.Name = "chkSwitchToMCErrors";
            chkSwitchToMCErrors.Size = new System.Drawing.Size(51, 17);
            chkSwitchToMCErrors.TabIndex = 8;
            chkSwitchToMCErrors.Text = "Error";
            chkSwitchToMCErrors.UseVisualStyleBackColor = true;
            // 
            // chkSwitchToMCWarnings
            // 
            chkSwitchToMCWarnings._mice = HuherkoCheckBox.MouseState.OUT;
            chkSwitchToMCWarnings.AutoSize = true;
            chkSwitchToMCWarnings.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkSwitchToMCWarnings.Location = new System.Drawing.Point(195, 87);
            chkSwitchToMCWarnings.Name = "chkSwitchToMCWarnings";
            chkSwitchToMCWarnings.Size = new System.Drawing.Size(71, 17);
            chkSwitchToMCWarnings.TabIndex = 7;
            chkSwitchToMCWarnings.Text = "Warning";
            chkSwitchToMCWarnings.UseVisualStyleBackColor = true;
            // 
            // groupBoxNotifications
            // 
            groupBoxNotifications.Controls.Add(labelNotificationsShowTypes);
            groupBoxNotifications.Controls.Add(labelSwitchToErrorsAndInfos);
            groupBoxNotifications.Controls.Add(chkSwitchToMCErrors);
            groupBoxNotifications.Controls.Add(chkShowErrorInMC);
            groupBoxNotifications.Controls.Add(chkSwitchToMCInformation);
            groupBoxNotifications.Controls.Add(chkShowWarningInMC);
            groupBoxNotifications.Controls.Add(chkSwitchToMCWarnings);
            groupBoxNotifications.Controls.Add(chkShowInfoInMC);
            groupBoxNotifications.Controls.Add(chkShowDebugInMC);
            groupBoxNotifications.Dock = System.Windows.Forms.DockStyle.Top;
            groupBoxNotifications.Location = new System.Drawing.Point(0, 0);
            groupBoxNotifications.Name = "groupBoxNotifications";
            groupBoxNotifications.Size = new System.Drawing.Size(610, 132);
            groupBoxNotifications.TabIndex = 0;
            groupBoxNotifications.TabStop = false;
            groupBoxNotifications.Text = "Notifications Panel";
            // 
            // labelNotificationsShowTypes
            // 
            labelNotificationsShowTypes.AutoSize = true;
            labelNotificationsShowTypes.Location = new System.Drawing.Point(6, 25);
            labelNotificationsShowTypes.Name = "labelNotificationsShowTypes";
            labelNotificationsShowTypes.Size = new System.Drawing.Size(147, 13);
            labelNotificationsShowTypes.TabIndex = 0;
            labelNotificationsShowTypes.Text = "Show these message types:";
            // 
            // chkShowErrorInMC
            // 
            chkShowErrorInMC._mice = HuherkoCheckBox.MouseState.OUT;
            chkShowErrorInMC.AutoSize = true;
            chkShowErrorInMC.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkShowErrorInMC.Location = new System.Drawing.Point(20, 110);
            chkShowErrorInMC.Name = "chkShowErrorInMC";
            chkShowErrorInMC.Size = new System.Drawing.Size(51, 17);
            chkShowErrorInMC.TabIndex = 4;
            chkShowErrorInMC.Text = "Error";
            chkShowErrorInMC.UseVisualStyleBackColor = true;
            // 
            // chkShowWarningInMC
            // 
            chkShowWarningInMC._mice = HuherkoCheckBox.MouseState.OUT;
            chkShowWarningInMC.AutoSize = true;
            chkShowWarningInMC.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkShowWarningInMC.Location = new System.Drawing.Point(20, 87);
            chkShowWarningInMC.Name = "chkShowWarningInMC";
            chkShowWarningInMC.Size = new System.Drawing.Size(71, 17);
            chkShowWarningInMC.TabIndex = 3;
            chkShowWarningInMC.Text = "Warning";
            chkShowWarningInMC.UseVisualStyleBackColor = true;
            // 
            // chkShowInfoInMC
            // 
            chkShowInfoInMC._mice = HuherkoCheckBox.MouseState.OUT;
            chkShowInfoInMC.AutoSize = true;
            chkShowInfoInMC.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkShowInfoInMC.Location = new System.Drawing.Point(20, 64);
            chkShowInfoInMC.Name = "chkShowInfoInMC";
            chkShowInfoInMC.Size = new System.Drawing.Size(87, 17);
            chkShowInfoInMC.TabIndex = 2;
            chkShowInfoInMC.Text = "Information";
            chkShowInfoInMC.UseVisualStyleBackColor = true;
            // 
            // chkShowDebugInMC
            // 
            chkShowDebugInMC._mice = HuherkoCheckBox.MouseState.OUT;
            chkShowDebugInMC.AutoSize = true;
            chkShowDebugInMC.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkShowDebugInMC.Location = new System.Drawing.Point(20, 41);
            chkShowDebugInMC.Name = "chkShowDebugInMC";
            chkShowDebugInMC.Size = new System.Drawing.Size(61, 17);
            chkShowDebugInMC.TabIndex = 1;
            chkShowDebugInMC.Text = "Debug";
            chkShowDebugInMC.UseVisualStyleBackColor = true;
            // 
            // groupBoxLogging
            // 
            groupBoxLogging.Controls.Add(tblLogging);
            groupBoxLogging.Controls.Add(chkLogToCurrentDir);
            groupBoxLogging.Controls.Add(buttonRestoreDefaultLogPath);
            groupBoxLogging.Controls.Add(buttonOpenLogFile);
            groupBoxLogging.Controls.Add(buttonSelectLogPath);
            groupBoxLogging.Controls.Add(labelLogTheseMsgTypes);
            groupBoxLogging.Controls.Add(labelLogFilePath);
            groupBoxLogging.Controls.Add(textBoxLogPath);
            groupBoxLogging.Dock = System.Windows.Forms.DockStyle.Top;
            groupBoxLogging.Location = new System.Drawing.Point(0, 132);
            groupBoxLogging.Name = "groupBoxLogging";
            groupBoxLogging.Size = new System.Drawing.Size(610, 173);
            groupBoxLogging.TabIndex = 1;
            groupBoxLogging.TabStop = false;
            groupBoxLogging.Text = "Logging";
            // 
            // tblLogging
            // 
            tblLogging.ColumnCount = 4;
            tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblLogging.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblLogging.Controls.Add(chkLogDebugMsgs, 0, 0);
            tblLogging.Controls.Add(chkLogInfoMsgs, 1, 0);
            tblLogging.Controls.Add(chkLogWarningMsgs, 2, 0);
            tblLogging.Controls.Add(chkLogErrorMsgs, 3, 0);
            tblLogging.Location = new System.Drawing.Point(9, 138);
            tblLogging.Name = "tblLogging";
            tblLogging.RowCount = 1;
            tblLogging.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tblLogging.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 25F));
            tblLogging.Size = new System.Drawing.Size(585, 25);
            tblLogging.TabIndex = 7;
            // 
            // chkLogDebugMsgs
            // 
            chkLogDebugMsgs._mice = HuherkoCheckBox.MouseState.OUT;
            chkLogDebugMsgs.AutoSize = true;
            chkLogDebugMsgs.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkLogDebugMsgs.Location = new System.Drawing.Point(3, 3);
            chkLogDebugMsgs.Name = "chkLogDebugMsgs";
            chkLogDebugMsgs.Size = new System.Drawing.Size(61, 17);
            chkLogDebugMsgs.TabIndex = 0;
            chkLogDebugMsgs.Text = "Debug";
            chkLogDebugMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogInfoMsgs
            // 
            chkLogInfoMsgs._mice = HuherkoCheckBox.MouseState.OUT;
            chkLogInfoMsgs.AutoSize = true;
            chkLogInfoMsgs.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkLogInfoMsgs.Location = new System.Drawing.Point(149, 3);
            chkLogInfoMsgs.Name = "chkLogInfoMsgs";
            chkLogInfoMsgs.Size = new System.Drawing.Size(87, 17);
            chkLogInfoMsgs.TabIndex = 1;
            chkLogInfoMsgs.Text = "Information";
            chkLogInfoMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogWarningMsgs
            // 
            chkLogWarningMsgs._mice = HuherkoCheckBox.MouseState.OUT;
            chkLogWarningMsgs.AutoSize = true;
            chkLogWarningMsgs.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkLogWarningMsgs.Location = new System.Drawing.Point(295, 3);
            chkLogWarningMsgs.Name = "chkLogWarningMsgs";
            chkLogWarningMsgs.Size = new System.Drawing.Size(71, 17);
            chkLogWarningMsgs.TabIndex = 2;
            chkLogWarningMsgs.Text = "Warning";
            chkLogWarningMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogErrorMsgs
            // 
            chkLogErrorMsgs._mice = HuherkoCheckBox.MouseState.OUT;
            chkLogErrorMsgs.AutoSize = true;
            chkLogErrorMsgs.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkLogErrorMsgs.Location = new System.Drawing.Point(441, 3);
            chkLogErrorMsgs.Name = "chkLogErrorMsgs";
            chkLogErrorMsgs.Size = new System.Drawing.Size(51, 17);
            chkLogErrorMsgs.TabIndex = 3;
            chkLogErrorMsgs.Text = "Error";
            chkLogErrorMsgs.UseVisualStyleBackColor = true;
            // 
            // chkLogToCurrentDir
            // 
            chkLogToCurrentDir._mice = HuherkoCheckBox.MouseState.OUT;
            chkLogToCurrentDir.AutoSize = true;
            chkLogToCurrentDir.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkLogToCurrentDir.Location = new System.Drawing.Point(9, 18);
            chkLogToCurrentDir.Name = "chkLogToCurrentDir";
            chkLogToCurrentDir.Size = new System.Drawing.Size(168, 17);
            chkLogToCurrentDir.TabIndex = 0;
            chkLogToCurrentDir.Text = "Log to application directory";
            chkLogToCurrentDir.UseVisualStyleBackColor = true;
            chkLogToCurrentDir.CheckedChanged += chkLogToCurrentDir_CheckedChanged;
            // 
            // buttonRestoreDefaultLogPath
            // 
            buttonRestoreDefaultLogPath._mice = HuherkoButton.MouseState.OUT;
            buttonRestoreDefaultLogPath.Location = new System.Drawing.Point(9, 85);
            buttonRestoreDefaultLogPath.Name = "buttonRestoreDefaultLogPath";
            buttonRestoreDefaultLogPath.Size = new System.Drawing.Size(179, 25);
            buttonRestoreDefaultLogPath.TabIndex = 5;
            buttonRestoreDefaultLogPath.Text = "Use Default";
            buttonRestoreDefaultLogPath.UseVisualStyleBackColor = true;
            buttonRestoreDefaultLogPath.Click += buttonRestoreDefaultLogPath_Click;
            // 
            // buttonOpenLogFile
            // 
            buttonOpenLogFile._mice = HuherkoButton.MouseState.OUT;
            buttonOpenLogFile.Location = new System.Drawing.Point(378, 85);
            buttonOpenLogFile.Name = "buttonOpenLogFile";
            buttonOpenLogFile.Size = new System.Drawing.Size(105, 25);
            buttonOpenLogFile.TabIndex = 3;
            buttonOpenLogFile.Text = "Open File";
            buttonOpenLogFile.UseVisualStyleBackColor = true;
            buttonOpenLogFile.Click += buttonOpenLogFile_Click;
            // 
            // buttonSelectLogPath
            // 
            buttonSelectLogPath._mice = HuherkoButton.MouseState.OUT;
            buttonSelectLogPath.Location = new System.Drawing.Point(489, 85);
            buttonSelectLogPath.Name = "buttonSelectLogPath";
            buttonSelectLogPath.Size = new System.Drawing.Size(105, 25);
            buttonSelectLogPath.TabIndex = 4;
            buttonSelectLogPath.Text = "Choose Path";
            buttonSelectLogPath.UseVisualStyleBackColor = true;
            buttonSelectLogPath.Click += buttonSelectLogPath_Click;
            // 
            // labelLogTheseMsgTypes
            // 
            labelLogTheseMsgTypes.AutoSize = true;
            labelLogTheseMsgTypes.Location = new System.Drawing.Point(6, 122);
            labelLogTheseMsgTypes.Name = "labelLogTheseMsgTypes";
            labelLogTheseMsgTypes.Size = new System.Drawing.Size(137, 13);
            labelLogTheseMsgTypes.TabIndex = 6;
            labelLogTheseMsgTypes.Text = "Log these message types:";
            // 
            // labelLogFilePath
            // 
            labelLogFilePath.AutoSize = true;
            labelLogFilePath.Location = new System.Drawing.Point(6, 38);
            labelLogFilePath.Name = "labelLogFilePath";
            labelLogFilePath.Size = new System.Drawing.Size(75, 13);
            labelLogFilePath.TabIndex = 1;
            labelLogFilePath.Text = "Log file path:";
            // 
            // textBoxLogPath
            // 
            textBoxLogPath.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            textBoxLogPath.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            textBoxLogPath.Location = new System.Drawing.Point(9, 57);
            textBoxLogPath.Name = "textBoxLogPath";
            textBoxLogPath.ReadOnly = true;
            textBoxLogPath.Size = new System.Drawing.Size(585, 22);
            textBoxLogPath.TabIndex = 2;
            //
            // groupBoxSyslog
            //
            groupBoxSyslog.Controls.Add(chkLogToSyslog);
            groupBoxSyslog.Controls.Add(labelSyslogServer);
            groupBoxSyslog.Controls.Add(textBoxSyslogServer);
            groupBoxSyslog.Controls.Add(labelSyslogPort);
            groupBoxSyslog.Controls.Add(numericSyslogPort);
            groupBoxSyslog.Dock = System.Windows.Forms.DockStyle.Top;
            groupBoxSyslog.Location = new System.Drawing.Point(0, 305);
            groupBoxSyslog.Name = "groupBoxSyslog";
            groupBoxSyslog.Size = new System.Drawing.Size(610, 75);
            groupBoxSyslog.TabIndex = 2;
            groupBoxSyslog.TabStop = false;
            groupBoxSyslog.Text = "Syslog";
            //
            // chkLogToSyslog
            //
            chkLogToSyslog._mice = HuherkoCheckBox.MouseState.OUT;
            chkLogToSyslog.AutoSize = true;
            chkLogToSyslog.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkLogToSyslog.Location = new System.Drawing.Point(9, 18);
            chkLogToSyslog.Name = "chkLogToSyslog";
            chkLogToSyslog.Size = new System.Drawing.Size(57, 17);
            chkLogToSyslog.TabIndex = 0;
            chkLogToSyslog.Text = "Enable";
            chkLogToSyslog.UseVisualStyleBackColor = true;
            chkLogToSyslog.CheckedChanged += chkLogToSyslog_CheckedChanged;
            //
            // labelSyslogServer
            //
            labelSyslogServer.AutoSize = true;
            labelSyslogServer.Location = new System.Drawing.Point(9, 48);
            labelSyslogServer.Name = "labelSyslogServer";
            labelSyslogServer.Size = new System.Drawing.Size(32, 13);
            labelSyslogServer.TabIndex = 1;
            labelSyslogServer.Text = "Host";
            //
            // textBoxSyslogServer
            //
            textBoxSyslogServer.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            textBoxSyslogServer.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            textBoxSyslogServer.Location = new System.Drawing.Point(51, 44);
            textBoxSyslogServer.Name = "textBoxSyslogServer";
            textBoxSyslogServer.Size = new System.Drawing.Size(390, 22);
            textBoxSyslogServer.TabIndex = 2;
            //
            // labelSyslogPort
            //
            labelSyslogPort.AutoSize = true;
            labelSyslogPort.Location = new System.Drawing.Point(455, 48);
            labelSyslogPort.Name = "labelSyslogPort";
            labelSyslogPort.Size = new System.Drawing.Size(26, 13);
            labelSyslogPort.TabIndex = 3;
            labelSyslogPort.Text = "Port";
            //
            // numericSyslogPort
            //
            numericSyslogPort.Location = new System.Drawing.Point(490, 44);
            numericSyslogPort.Maximum = 65535;
            numericSyslogPort.Minimum = 1;
            numericSyslogPort.Name = "numericSyslogPort";
            numericSyslogPort.Size = new System.Drawing.Size(100, 22);
            numericSyslogPort.TabIndex = 4;
            numericSyslogPort.Value = 514;
            // 
            // groupBoxPopups
            // 
            groupBoxPopups.Controls.Add(tblPopups);
            groupBoxPopups.Controls.Add(labelPopupShowTypes);
            groupBoxPopups.Dock = System.Windows.Forms.DockStyle.Top;
            groupBoxPopups.Location = new System.Drawing.Point(0, 380);
            groupBoxPopups.Name = "groupBoxPopups";
            groupBoxPopups.Size = new System.Drawing.Size(610, 74);
            groupBoxPopups.TabIndex = 2;
            groupBoxPopups.TabStop = false;
            groupBoxPopups.Text = "Pop-ups";
            // 
            // tblPopups
            // 
            tblPopups.ColumnCount = 4;
            tblPopups.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblPopups.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblPopups.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblPopups.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 25F));
            tblPopups.Controls.Add(chkPopupDebug, 0, 0);
            tblPopups.Controls.Add(chkPopupError, 3, 0);
            tblPopups.Controls.Add(chkPopupInfo, 1, 0);
            tblPopups.Controls.Add(chkPopupWarning, 2, 0);
            tblPopups.Location = new System.Drawing.Point(11, 40);
            tblPopups.Name = "tblPopups";
            tblPopups.RowCount = 1;
            tblPopups.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tblPopups.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 25F));
            tblPopups.Size = new System.Drawing.Size(584, 25);
            tblPopups.TabIndex = 1;
            // 
            // chkPopupDebug
            // 
            chkPopupDebug._mice = HuherkoCheckBox.MouseState.OUT;
            chkPopupDebug.AutoSize = true;
            chkPopupDebug.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkPopupDebug.Location = new System.Drawing.Point(3, 3);
            chkPopupDebug.Name = "chkPopupDebug";
            chkPopupDebug.Size = new System.Drawing.Size(61, 17);
            chkPopupDebug.TabIndex = 0;
            chkPopupDebug.Text = "Debug";
            chkPopupDebug.UseVisualStyleBackColor = true;
            // 
            // chkPopupError
            // 
            chkPopupError._mice = HuherkoCheckBox.MouseState.OUT;
            chkPopupError.AutoSize = true;
            chkPopupError.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkPopupError.Location = new System.Drawing.Point(441, 3);
            chkPopupError.Name = "chkPopupError";
            chkPopupError.Size = new System.Drawing.Size(51, 17);
            chkPopupError.TabIndex = 3;
            chkPopupError.Text = "Error";
            chkPopupError.UseVisualStyleBackColor = true;
            // 
            // chkPopupInfo
            // 
            chkPopupInfo._mice = HuherkoCheckBox.MouseState.OUT;
            chkPopupInfo.AutoSize = true;
            chkPopupInfo.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkPopupInfo.Location = new System.Drawing.Point(149, 3);
            chkPopupInfo.Name = "chkPopupInfo";
            chkPopupInfo.Size = new System.Drawing.Size(87, 17);
            chkPopupInfo.TabIndex = 1;
            chkPopupInfo.Text = "Information";
            chkPopupInfo.UseVisualStyleBackColor = true;
            // 
            // chkPopupWarning
            // 
            chkPopupWarning._mice = HuherkoCheckBox.MouseState.OUT;
            chkPopupWarning.AutoSize = true;
            chkPopupWarning.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            chkPopupWarning.Location = new System.Drawing.Point(295, 3);
            chkPopupWarning.Name = "chkPopupWarning";
            chkPopupWarning.Size = new System.Drawing.Size(71, 17);
            chkPopupWarning.TabIndex = 2;
            chkPopupWarning.Text = "Warning";
            chkPopupWarning.UseVisualStyleBackColor = true;
            // 
            // labelPopupShowTypes
            // 
            labelPopupShowTypes.AutoSize = true;
            labelPopupShowTypes.Location = new System.Drawing.Point(8, 24);
            labelPopupShowTypes.Name = "labelPopupShowTypes";
            labelPopupShowTypes.Size = new System.Drawing.Size(147, 13);
            labelPopupShowTypes.TabIndex = 0;
            labelPopupShowTypes.Text = "Show these message types:";
            // 
            // lblRegistrySettingsUsedInfo
            // 
            lblRegistrySettingsUsedInfo.BackColor = System.Drawing.SystemColors.ControlLight;
            lblRegistrySettingsUsedInfo.Dock = System.Windows.Forms.DockStyle.Top;
            lblRegistrySettingsUsedInfo.ForeColor = System.Drawing.SystemColors.ControlText;
            lblRegistrySettingsUsedInfo.Location = new System.Drawing.Point(0, 454);
            lblRegistrySettingsUsedInfo.Name = "lblRegistrySettingsUsedInfo";
            lblRegistrySettingsUsedInfo.Padding = new System.Windows.Forms.Padding(0, 2, 0, 0);
            lblRegistrySettingsUsedInfo.Size = new System.Drawing.Size(610, 30);
            lblRegistrySettingsUsedInfo.TabIndex = 3;
            lblRegistrySettingsUsedInfo.Text = "Some settings are configured by your Administrator. Please contact your administrator for more information.";
            lblRegistrySettingsUsedInfo.Visible = false;
            // 
            // NotificationsPage
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            Controls.Add(groupBoxPopups);
            Controls.Add(groupBoxSyslog);
            Controls.Add(groupBoxLogging);
            Controls.Add(groupBoxNotifications);
            Controls.Add(lblRegistrySettingsUsedInfo);
            Margin = new System.Windows.Forms.Padding(4);
            Name = "NotificationsPage";
            Size = new System.Drawing.Size(610, 490);
            groupBoxNotifications.ResumeLayout(false);
            groupBoxNotifications.PerformLayout();
            groupBoxLogging.ResumeLayout(false);
            groupBoxLogging.PerformLayout();
            tblLogging.ResumeLayout(false);
            tblLogging.PerformLayout();
            groupBoxSyslog.ResumeLayout(false);
            groupBoxSyslog.PerformLayout();
            groupBoxPopups.ResumeLayout(false);
            groupBoxPopups.PerformLayout();
            tblPopups.ResumeLayout(false);
            tblPopups.PerformLayout();
            ResumeLayout(false);
        }

        internal Controls.HuherkoLabel labelSwitchToErrorsAndInfos;
        internal HuherkoCheckBox chkSwitchToMCInformation;
        internal HuherkoCheckBox chkSwitchToMCErrors;
        internal HuherkoCheckBox chkSwitchToMCWarnings;
        private Controls.HuherkoLabel labelNotificationsShowTypes;
        private HuherkoCheckBox chkShowErrorInMC;
        private HuherkoCheckBox chkShowWarningInMC;
        private HuherkoCheckBox chkShowInfoInMC;
        private HuherkoCheckBox chkShowDebugInMC;
        private System.Windows.Forms.SaveFileDialog saveFileDialogLogging;
        private Controls.HuherkoLabel labelLogFilePath;
        private Controls.HuherkoTextBox textBoxLogPath;
        private HuherkoButton buttonSelectLogPath;
        private Controls.HuherkoLabel labelLogTheseMsgTypes;
        private HuherkoCheckBox chkLogErrorMsgs;
        private HuherkoCheckBox chkLogWarningMsgs;
        private HuherkoCheckBox chkLogInfoMsgs;
        private HuherkoCheckBox chkLogDebugMsgs;
        private HuherkoButton buttonOpenLogFile;
        private HuherkoButton buttonRestoreDefaultLogPath;
        private HuherkoCheckBox chkPopupError;
        private Controls.HuherkoLabel labelPopupShowTypes;
        private HuherkoCheckBox chkPopupWarning;
        private HuherkoCheckBox chkPopupDebug;
        private HuherkoCheckBox chkPopupInfo;
        private HuherkoCheckBox chkLogToCurrentDir;
        private System.Windows.Forms.TableLayoutPanel tblLogging;
        private System.Windows.Forms.TableLayoutPanel tblPopups;
        private HuherkoGroupBox groupBoxSyslog;
        private HuherkoCheckBox chkLogToSyslog;
        private Controls.HuherkoLabel labelSyslogServer;
        private HuherkoTextBox textBoxSyslogServer;
        private Controls.HuherkoLabel labelSyslogPort;
        private System.Windows.Forms.NumericUpDown numericSyslogPort;
        private HuherkoGroupBox groupBoxNotifications;
        private HuherkoGroupBox groupBoxLogging;
        private HuherkoGroupBox groupBoxPopups;
        internal System.Windows.Forms.Label lblRegistrySettingsUsedInfo;
        //Required by the Windows Form Designer
        private System.ComponentModel.Container components = null;
    }
}
