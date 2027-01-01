

using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Forms.OptionsPages
{
    public sealed partial class AdvancedPage : OptionsPage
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
            lblMaximumPuttyWaitTime = new HuherkoLabel();
            chkAutomaticReconnect = new HuherkoCheckBox();
            numPuttyWaitTime = new HuherkoNumericUpDown();
            chkUseCustomPuttyPath = new HuherkoCheckBox();
            lblConfigurePuttySessions = new HuherkoLabel();
            numUVNCSCPort = new HuherkoNumericUpDown();
            txtCustomPuttyPath = new HuherkoTextBox();
            btnLaunchPutty = new HuherkoButton();
            lblUVNCSCPort = new HuherkoLabel();
            lblSeconds = new HuherkoLabel();
            btnBrowseCustomPuttyPath = new HuherkoButton();
            chkLoadBalanceInfoUseUtf8 = new HuherkoCheckBox();
            chkSendDesktopScaleFactor = new HuherkoCheckBox();
            chkNoReconnect = new HuherkoCheckBox();
            chkShowPuttySessionsInTree = new HuherkoCheckBox();
            chkUseUserProfiles = new HuherkoCheckBox();
            chkConfirmSessionLogOff = new HuherkoCheckBox();
            lblWinBoxPath = new HuherkoLabel();
            txtWinBoxPath = new HuherkoTextBox();
            btnBrowseWinBoxPath = new HuherkoButton();
            lblWinBoxPassword = new HuherkoLabel();
            cboWinBoxPassword = new HuherkoComboBox();
            ((System.ComponentModel.ISupportInitialize)numPuttyWaitTime).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numUVNCSCPort).BeginInit();
            SuspendLayout();
            // 
            // lblMaximumPuttyWaitTime
            // 
            lblMaximumPuttyWaitTime.Location = new System.Drawing.Point(9, 174);
            lblMaximumPuttyWaitTime.Name = "lblMaximumPuttyWaitTime";
            lblMaximumPuttyWaitTime.Size = new System.Drawing.Size(364, 20);
            lblMaximumPuttyWaitTime.TabIndex = 7;
            lblMaximumPuttyWaitTime.Text = "Maximum PuTTY wait time:";
            lblMaximumPuttyWaitTime.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // chkAutomaticReconnect
            // 
            chkAutomaticReconnect._mice = HuherkoCheckBox.MouseState.OUT;
            chkAutomaticReconnect.AutoSize = true;
            chkAutomaticReconnect.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkAutomaticReconnect.Location = new System.Drawing.Point(9, 8);
            chkAutomaticReconnect.Name = "chkAutomaticReconnect";
            chkAutomaticReconnect.Size = new System.Drawing.Size(421, 17);
            chkAutomaticReconnect.TabIndex = 1;
            chkAutomaticReconnect.Text = "Display reconnection dialog when disconnected from server (RDP && ICA only)";
            chkAutomaticReconnect.UseVisualStyleBackColor = true;
            chkAutomaticReconnect.CheckedChanged += chkAutomaticReconnect_CheckedChanged;
            // 
            // numPuttyWaitTime
            // 
            numPuttyWaitTime.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            numPuttyWaitTime.Location = new System.Drawing.Point(379, 175);
            numPuttyWaitTime.Margin = new System.Windows.Forms.Padding(6);
            numPuttyWaitTime.Maximum = new decimal(new int[] { 999, 0, 0, 0 });
            numPuttyWaitTime.Name = "numPuttyWaitTime";
            numPuttyWaitTime.Size = new System.Drawing.Size(64, 22);
            numPuttyWaitTime.TabIndex = 7;
            numPuttyWaitTime.Value = new decimal(new int[] { 5, 0, 0, 0 });
            // 
            // chkUseCustomPuttyPath
            // 
            chkUseCustomPuttyPath._mice = HuherkoCheckBox.MouseState.OUT;
            chkUseCustomPuttyPath.AutoSize = true;
            chkUseCustomPuttyPath.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkUseCustomPuttyPath.Location = new System.Drawing.Point(9, 78);
            chkUseCustomPuttyPath.Name = "chkUseCustomPuttyPath";
            chkUseCustomPuttyPath.Size = new System.Drawing.Size(146, 17);
            chkUseCustomPuttyPath.TabIndex = 3;
            chkUseCustomPuttyPath.Text = "Use custom PuTTY path:";
            chkUseCustomPuttyPath.UseVisualStyleBackColor = true;
            chkUseCustomPuttyPath.CheckedChanged += chkUseCustomPuttyPath_CheckedChanged;
            // 
            // lblConfigurePuttySessions
            // 
            lblConfigurePuttySessions.Location = new System.Drawing.Point(9, 138);
            lblConfigurePuttySessions.Name = "lblConfigurePuttySessions";
            lblConfigurePuttySessions.Size = new System.Drawing.Size(364, 25);
            lblConfigurePuttySessions.TabIndex = 5;
            lblConfigurePuttySessions.Text = "To configure PuTTY sessions click this button:";
            lblConfigurePuttySessions.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // numUVNCSCPort
            // 
            numUVNCSCPort.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            numUVNCSCPort.Location = new System.Drawing.Point(379, 202);
            numUVNCSCPort.Margin = new System.Windows.Forms.Padding(6);
            numUVNCSCPort.Maximum = new decimal(new int[] { 65535, 0, 0, 0 });
            numUVNCSCPort.Name = "numUVNCSCPort";
            numUVNCSCPort.Size = new System.Drawing.Size(64, 22);
            numUVNCSCPort.TabIndex = 8;
            numUVNCSCPort.Value = new decimal(new int[] { 5500, 0, 0, 0 });
            numUVNCSCPort.Visible = false;
            // 
            // txtCustomPuttyPath
            // 
            txtCustomPuttyPath.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtCustomPuttyPath.Enabled = false;
            txtCustomPuttyPath.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtCustomPuttyPath.Location = new System.Drawing.Point(27, 100);
            txtCustomPuttyPath.Name = "txtCustomPuttyPath";
            txtCustomPuttyPath.Size = new System.Drawing.Size(346, 22);
            txtCustomPuttyPath.TabIndex = 4;
            txtCustomPuttyPath.TextChanged += txtCustomPuttyPath_TextChanged;
            // 
            // btnLaunchPutty
            // 
            btnLaunchPutty._mice = HuherkoButton.MouseState.OUT;
            btnLaunchPutty.Image = Properties.Resources.PuttyConfig;
            btnLaunchPutty.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnLaunchPutty.Location = new System.Drawing.Point(379, 138);
            btnLaunchPutty.Name = "btnLaunchPutty";
            btnLaunchPutty.Size = new System.Drawing.Size(122, 25);
            btnLaunchPutty.TabIndex = 6;
            btnLaunchPutty.Text = "Launch PuTTY";
            btnLaunchPutty.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            btnLaunchPutty.UseVisualStyleBackColor = true;
            btnLaunchPutty.Click += btnLaunchPutty_Click;
            // 
            // lblUVNCSCPort
            // 
            lblUVNCSCPort.Location = new System.Drawing.Point(9, 202);
            lblUVNCSCPort.Name = "lblUVNCSCPort";
            lblUVNCSCPort.Size = new System.Drawing.Size(364, 19);
            lblUVNCSCPort.TabIndex = 10;
            lblUVNCSCPort.Text = "UltraVNC SingleClick Listening Port:";
            lblUVNCSCPort.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            lblUVNCSCPort.Visible = false;
            // 
            // lblSeconds
            // 
            lblSeconds.AutoSize = true;
            lblSeconds.Location = new System.Drawing.Point(445, 178);
            lblSeconds.Name = "lblSeconds";
            lblSeconds.Size = new System.Drawing.Size(49, 13);
            lblSeconds.TabIndex = 9;
            lblSeconds.Text = "seconds";
            // 
            // btnBrowseCustomPuttyPath
            // 
            btnBrowseCustomPuttyPath._mice = HuherkoButton.MouseState.OUT;
            btnBrowseCustomPuttyPath.Enabled = false;
            btnBrowseCustomPuttyPath.Location = new System.Drawing.Point(379, 99);
            btnBrowseCustomPuttyPath.Name = "btnBrowseCustomPuttyPath";
            btnBrowseCustomPuttyPath.Size = new System.Drawing.Size(122, 25);
            btnBrowseCustomPuttyPath.TabIndex = 5;
            btnBrowseCustomPuttyPath.Text = "Browse...";
            btnBrowseCustomPuttyPath.UseVisualStyleBackColor = true;
            btnBrowseCustomPuttyPath.Click += btnBrowseCustomPuttyPath_Click;
            // 
            // chkLoadBalanceInfoUseUtf8
            // 
            chkLoadBalanceInfoUseUtf8._mice = HuherkoCheckBox.MouseState.OUT;
            chkLoadBalanceInfoUseUtf8.AutoSize = true;
            chkLoadBalanceInfoUseUtf8.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkLoadBalanceInfoUseUtf8.Location = new System.Drawing.Point(9, 54);
            chkLoadBalanceInfoUseUtf8.Name = "chkLoadBalanceInfoUseUtf8";
            chkLoadBalanceInfoUseUtf8.Size = new System.Drawing.Size(317, 17);
            chkLoadBalanceInfoUseUtf8.TabIndex = 2;
            chkLoadBalanceInfoUseUtf8.Text = "Use UTF8 encoding for RDP \"Load Balance Info\" property";
            chkLoadBalanceInfoUseUtf8.UseVisualStyleBackColor = true;
            // 
            // chkSendDesktopScaleFactor
            // 
            chkSendDesktopScaleFactor._mice = HuherkoCheckBox.MouseState.OUT;
            chkSendDesktopScaleFactor.AutoSize = true;
            chkSendDesktopScaleFactor.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkSendDesktopScaleFactor.Location = new System.Drawing.Point(9, 290);
            chkSendDesktopScaleFactor.Name = "chkSendDesktopScaleFactor";
            chkSendDesktopScaleFactor.Size = new System.Drawing.Size(430, 17);
            chkSendDesktopScaleFactor.TabIndex = 14;
            chkSendDesktopScaleFactor.Text = "Send my display scaling (DPI) to the remote computer";
            chkSendDesktopScaleFactor.UseVisualStyleBackColor = true;
            // 
            // chkNoReconnect
            // 
            chkNoReconnect._mice = HuherkoCheckBox.MouseState.OUT;
            chkNoReconnect.AutoSize = true;
            chkNoReconnect.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkNoReconnect.Location = new System.Drawing.Point(27, 31);
            chkNoReconnect.Name = "chkNoReconnect";
            chkNoReconnect.Size = new System.Drawing.Size(430, 17);
            chkNoReconnect.TabIndex = 11;
            chkNoReconnect.Text = "Automatically try to reconnect when disconnected from server (RDP && ICA only)";
            chkNoReconnect.UseVisualStyleBackColor = true;
            chkNoReconnect.CheckedChanged += chkNoReconnect_CheckedChanged;
            // 
            // chkShowPuttySessionsInTree
            // 
            chkShowPuttySessionsInTree._mice = HuherkoCheckBox.MouseState.OUT;
            chkShowPuttySessionsInTree.AutoSize = true;
            chkShowPuttySessionsInTree.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkShowPuttySessionsInTree.Location = new System.Drawing.Point(27, 234);
            chkShowPuttySessionsInTree.Name = "chkShowPuttySessionsInTree";
            chkShowPuttySessionsInTree.Size = new System.Drawing.Size(194, 17);
            chkShowPuttySessionsInTree.TabIndex = 12;
            chkShowPuttySessionsInTree.Text = "Show PuTTY saved sessions in tree";
            chkShowPuttySessionsInTree.UseVisualStyleBackColor = true;
            //
            // chkUseUserProfiles
            //
            chkUseUserProfiles._mice = HuherkoCheckBox.MouseState.OUT;
            chkUseUserProfiles.AutoSize = true;
            chkUseUserProfiles.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkUseUserProfiles.Location = new System.Drawing.Point(9, 266);
            chkUseUserProfiles.Name = "chkUseUserProfiles";
            chkUseUserProfiles.Size = new System.Drawing.Size(430, 17);
            chkUseUserProfiles.TabIndex = 13;
            chkUseUserProfiles.Text = "Use user profiles to store connections (experimental, takes effect after restart)";
            chkUseUserProfiles.UseVisualStyleBackColor = true;
            //
            // chkConfirmSessionLogOff
            //
            chkConfirmSessionLogOff._mice = HuherkoCheckBox.MouseState.OUT;
            chkConfirmSessionLogOff.AutoSize = true;
            chkConfirmSessionLogOff.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            chkConfirmSessionLogOff.Location = new System.Drawing.Point(9, 314);
            chkConfirmSessionLogOff.Name = "chkConfirmSessionLogOff";
            chkConfirmSessionLogOff.Size = new System.Drawing.Size(430, 17);
            chkConfirmSessionLogOff.TabIndex = 15;
            chkConfirmSessionLogOff.Text = "Ask before logging off a session";
            chkConfirmSessionLogOff.UseVisualStyleBackColor = true;
            //
            // lblWinBoxPath
            //
            lblWinBoxPath.AutoSize = true;
            lblWinBoxPath.Location = new System.Drawing.Point(6, 342);
            lblWinBoxPath.Name = "lblWinBoxPath";
            lblWinBoxPath.Size = new System.Drawing.Size(200, 13);
            lblWinBoxPath.TabIndex = 16;
            lblWinBoxPath.Text = "WinBox program for MikroTik routers:";
            //
            // txtWinBoxPath
            //
            txtWinBoxPath.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            txtWinBoxPath.Font = new System.Drawing.Font("Segoe UI", 8.25F);
            txtWinBoxPath.Location = new System.Drawing.Point(27, 362);
            txtWinBoxPath.Name = "txtWinBoxPath";
            txtWinBoxPath.Size = new System.Drawing.Size(346, 22);
            txtWinBoxPath.TabIndex = 17;
            //
            // btnBrowseWinBoxPath
            //
            btnBrowseWinBoxPath._mice = HuherkoButton.MouseState.OUT;
            btnBrowseWinBoxPath.Location = new System.Drawing.Point(379, 361);
            btnBrowseWinBoxPath.Name = "btnBrowseWinBoxPath";
            btnBrowseWinBoxPath.Size = new System.Drawing.Size(122, 25);
            btnBrowseWinBoxPath.TabIndex = 18;
            btnBrowseWinBoxPath.Text = "Browse...";
            btnBrowseWinBoxPath.UseVisualStyleBackColor = true;
            btnBrowseWinBoxPath.Click += btnBrowseWinBoxPath_Click;
            //
            // lblWinBoxPassword
            //
            lblWinBoxPassword.AutoSize = true;
            lblWinBoxPassword.Location = new System.Drawing.Point(24, 393);
            lblWinBoxPassword.Name = "lblWinBoxPassword";
            lblWinBoxPassword.Size = new System.Drawing.Size(120, 13);
            lblWinBoxPassword.TabIndex = 19;
            lblWinBoxPassword.Text = "Password for WinBox:";
            //
            // cboWinBoxPassword
            //
            cboWinBoxPassword._mice = HuherkoComboBox.MouseState.HOVER;
            cboWinBoxPassword.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            cboWinBoxPassword.FormattingEnabled = true;
            cboWinBoxPassword.Location = new System.Drawing.Point(227, 390);
            cboWinBoxPassword.Name = "cboWinBoxPassword";
            cboWinBoxPassword.Size = new System.Drawing.Size(274, 21);
            cboWinBoxPassword.TabIndex = 20;
            //
            // AdvancedPage
            //
            AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            Controls.Add(lblWinBoxPath);
            Controls.Add(txtWinBoxPath);
            Controls.Add(btnBrowseWinBoxPath);
            Controls.Add(lblWinBoxPassword);
            Controls.Add(cboWinBoxPassword);
            Controls.Add(chkConfirmSessionLogOff);
            Controls.Add(chkUseUserProfiles);
            Controls.Add(chkShowPuttySessionsInTree);
            Controls.Add(chkNoReconnect);
            Controls.Add(chkLoadBalanceInfoUseUtf8);
            Controls.Add(chkSendDesktopScaleFactor);
            Controls.Add(lblMaximumPuttyWaitTime);
            Controls.Add(chkAutomaticReconnect);
            Controls.Add(numPuttyWaitTime);
            Controls.Add(chkUseCustomPuttyPath);
            Controls.Add(lblConfigurePuttySessions);
            Controls.Add(numUVNCSCPort);
            Controls.Add(txtCustomPuttyPath);
            Controls.Add(btnLaunchPutty);
            Controls.Add(lblUVNCSCPort);
            Controls.Add(lblSeconds);
            Controls.Add(btnBrowseCustomPuttyPath);
            Margin = new System.Windows.Forms.Padding(4);
            Name = "AdvancedPage";
            Size = new System.Drawing.Size(589, 440);
            ((System.ComponentModel.ISupportInitialize)numPuttyWaitTime).EndInit();
            ((System.ComponentModel.ISupportInitialize)numUVNCSCPort).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        internal Controls.HuherkoLabel lblMaximumPuttyWaitTime;
        internal HuherkoCheckBox chkAutomaticReconnect;
        internal Controls.HuherkoNumericUpDown numPuttyWaitTime;
        internal HuherkoCheckBox chkUseCustomPuttyPath;
        internal Controls.HuherkoLabel lblConfigurePuttySessions;
        internal Controls.HuherkoNumericUpDown numUVNCSCPort;
        internal Controls.HuherkoTextBox txtCustomPuttyPath;
        internal HuherkoButton btnLaunchPutty;
        internal Controls.HuherkoLabel lblUVNCSCPort;
        internal Controls.HuherkoLabel lblSeconds;
        internal HuherkoButton btnBrowseCustomPuttyPath;
        private HuherkoCheckBox chkLoadBalanceInfoUseUtf8;
        private HuherkoCheckBox chkSendDesktopScaleFactor;
        internal HuherkoCheckBox chkNoReconnect;
        internal HuherkoCheckBox chkShowPuttySessionsInTree;
        internal HuherkoCheckBox chkUseUserProfiles;
        internal HuherkoCheckBox chkConfirmSessionLogOff;
        internal HuherkoLabel lblWinBoxPath;
        internal HuherkoTextBox txtWinBoxPath;
        internal HuherkoButton btnBrowseWinBoxPath;
        internal HuherkoLabel lblWinBoxPassword;
        internal HuherkoComboBox cboWinBoxPassword;
        //Required by the Windows Form Designer
        private System.ComponentModel.Container components = null;
    }
}
