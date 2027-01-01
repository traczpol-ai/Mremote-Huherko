using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using ExternalConnectors.AWS;
using HuherkoRemote.App;
using HuherkoRemote.Config;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Connection;
using HuherkoRemote.Plugins;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Settings.Registry;

namespace HuherkoRemote.UI.Forms.OptionsPages
{
    [SupportedOSPlatform("windows")]
    public sealed partial class ConnectionsPage
    {
        #region Private Fields
        private OptRegistryConnectionsPage pageRegSettingsInstance;
        private IReadOnlyList<(string Code, string Place)> _customAwsRegions = [];
        private string[] _awsRegionCodes = [];

        #endregion

        public ConnectionsPage()
        {
            InitializeComponent();
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
            ApplyTheme();
            PageIcon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.ASPWebSite_16x);

            /* 
             * Comments added: Jun 15, 2024 
             * These settings are not used on the settings page. It doesn't matter if they are set or not; nothing happens:
             * 1) chkSaveConnectionsAfterEveryEdit: never used
            */
            chkSaveConnectionsAfterEveryEdit.Visible = false; // Temporary hide control, never used, added: Jun 15, 2024 
            
            // Reload settings when page becomes visible to reflect any changes made outside the Options dialog
            VisibleChanged += ConnectionsPage_VisibleChanged;
        }

        private void ConnectionsPage_VisibleChanged(object sender, EventArgs e)
        {
            if (Visible)
            {
                LoadSettings();
            }
        }

        public override string PageName
        {
            get => Language.Connections;
            set { }
        }

        public override void ApplyLanguage()
        {
            base.ApplyLanguage();

            chkSingleClickOnConnectionOpensIt.Text = Language.SingleClickOnConnectionOpensIt;
            chkSingleClickOnOpenedConnectionSwitchesToIt.Text = Language.SingleClickOnOpenConnectionSwitchesToIt;
            chkConnectionTreeTrackActiveConnection.Text = Language.TrackActiveConnectionInConnectionTree;
            chkHostnameLikeDisplayName.Text = Language.SetHostnameLikeDisplayName;
            chkUseFilterSearch.Text = Language.FilterSearchMatchesInConnectionTree;
            chkPlaceSearchBarAboveConnectionTree.Text = Language.PlaceSearchBarAboveConnectionTree;
            chkDoNotTrimUsername.Text = Language.DoNotTrimUsername;
            chkSlowClickRename.Text = Language.SlowClickRenameEnabled;
            chkShowServerStatus.Text = Language.ShowServerStatus;
            lblShowServerStatus.Text = Language.ShowServerStatusHelp;

            lblRdpReconnectionCount.Text = Language.RdpReconnectCount;
            lblRDPConTimeout.Text = Language.RdpOverallConnectionTimeout;
            lblAutoSave1.Text = Language.AutoSaveEvery;
            lblAwsRegion.Text = Language.Ec2DefaultRegionOption;
            btnAwsRegions.Text = Language.Ec2CustomRegions;

            lblClosingConnections.Text = Language.ClosingConnections;
            radCloseWarnAll.Text = Language._CloseWarnAll;
            radCloseWarnMultiple.Text = Language.RadioCloseWarnMultiple;
            radCloseWarnExit.Text = Language.RadioCloseWarnExit;
            radCloseWarnNever.Text = Language.RadioCloseWarnNever;

            lblRegistrySettingsUsedInfo.Text = Language.OptionsCompanyPolicyMessage;
        }

        public override void LoadSettings()
        {
            chkSingleClickOnConnectionOpensIt.Checked = Settings.Default.SingleClickOnConnectionOpensIt;
            chkSingleClickOnOpenedConnectionSwitchesToIt.Checked = Settings.Default.SingleClickSwitchesToOpenConnection;
            chkConnectionTreeTrackActiveConnection.Checked = Settings.Default.TrackActiveConnectionInConnectionTree;
            chkHostnameLikeDisplayName.Checked = Settings.Default.SetHostnameLikeDisplayName;

            chkUseFilterSearch.Checked = Settings.Default.UseFilterSearch;
            chkPlaceSearchBarAboveConnectionTree.Checked = Settings.Default.PlaceSearchBarAboveConnectionTree;
            chkDoNotTrimUsername.Checked = Settings.Default.DoNotTrimUsername;
            chkSlowClickRename.Checked = Settings.Default.SlowClickRenameEnabled;
            chkShowServerStatus.Checked = Settings.Default.ShowServerStatus;

            numRdpReconnectionCount.Value = Convert.ToDecimal(Settings.Default.RdpReconnectionCount);
            numRDPConTimeout.Value = Convert.ToDecimal(Settings.Default.ConRDPOverallConnectionTimeout);
            numAutoSave.Value = Convert.ToDecimal(Properties.OptionsBackupPage.Default.AutoSaveEveryMinutes);

            _customAwsRegions = AwsRegions.ReadCustom(Settings.Default.CustomAwsRegions);
            ShowAwsRegions(AwsRegions.Parse(Settings.Default.ConDefaultEC2Region) is { Length: > 0 } region ? region : AwsRegions.Fallback);

            // Load ConfirmCloseConnection setting
            switch (Settings.Default.ConfirmCloseConnection)
            {
                case (int)ConfirmCloseEnum.Never:
                    radCloseWarnNever.Checked = true;
                    break;
                case (int)ConfirmCloseEnum.Exit:
                    radCloseWarnExit.Checked = true;
                    break;
                case (int)ConfirmCloseEnum.Multiple:
                    radCloseWarnMultiple.Checked = true;
                    break;
                case (int)ConfirmCloseEnum.All:
                    radCloseWarnAll.Checked = true;
                    break;
                default:
                    radCloseWarnAll.Checked = true;
                    break;
            }

            if (Properties.OptionsBackupPage.Default.SaveConnectionsFrequency == (int)ConnectionsBackupFrequencyEnum.Unassigned)
            {
                if (Properties.OptionsBackupPage.Default.SaveConnectionsAfterEveryEdit)
                {
                    Properties.OptionsBackupPage.Default.SaveConnectionsFrequency = (int)ConnectionsBackupFrequencyEnum.OnEdit;
                }
                else if (Properties.OptionsBackupPage.Default.SaveConsOnExit)
                {
                    Properties.OptionsBackupPage.Default.SaveConnectionsFrequency = (int)ConnectionsBackupFrequencyEnum.OnExit;
                }
                else
                {
                    Properties.OptionsBackupPage.Default.SaveConnectionsFrequency = (int)ConnectionsBackupFrequencyEnum.Never;
                }
            }
        }

        public override void SaveSettings()
        {
            Properties.Settings.Default.SingleClickOnConnectionOpensIt = chkSingleClickOnConnectionOpensIt.Checked;
            Properties.Settings.Default.SingleClickSwitchesToOpenConnection = chkSingleClickOnOpenedConnectionSwitchesToIt.Checked;
            Properties.Settings.Default.TrackActiveConnectionInConnectionTree = chkConnectionTreeTrackActiveConnection.Checked;
            Properties.Settings.Default.SetHostnameLikeDisplayName = chkHostnameLikeDisplayName.Checked;

            Properties.Settings.Default.UseFilterSearch = chkUseFilterSearch.Checked;
            Properties.Settings.Default.PlaceSearchBarAboveConnectionTree = chkPlaceSearchBarAboveConnectionTree.Checked;
            Properties.Settings.Default.DoNotTrimUsername = chkDoNotTrimUsername.Checked;
            Properties.Settings.Default.SlowClickRenameEnabled = chkSlowClickRename.Checked;
            Properties.Settings.Default.ShowServerStatus = chkShowServerStatus.Checked;

            Properties.Settings.Default.RdpReconnectionCount = (int)numRdpReconnectionCount.Value;
            Properties.Settings.Default.ConRDPOverallConnectionTimeout = (int)numRDPConTimeout.Value;
            Properties.OptionsBackupPage.Default.AutoSaveEveryMinutes = (int)numAutoSave.Value;
            AutoSaveTimer.ApplyOptions(FrmMain.Default.tmrAutoSave);

            Settings.Default.CustomAwsRegions = AwsRegions.WriteCustom(_customAwsRegions);
            if (SelectedAwsRegion is { } region)
            {
                Settings.Default.ConDefaultEC2Region = region;
                // The default connection is written over the settings when one of its other properties is changed.
                DefaultConnectionInfo.Instance.EC2Region = region;
            }

            // Save ConfirmCloseConnection setting
            if (radCloseWarnNever.Checked)
            {
                Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.Never;
            }
            else if (radCloseWarnExit.Checked)
            {
                Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.Exit;
            }
            else if (radCloseWarnMultiple.Checked)
            {
                Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.Multiple;
            }
            else if (radCloseWarnAll.Checked)
            {
                Settings.Default.ConfirmCloseConnection = (int)ConfirmCloseEnum.All;
            }
        }

        /// <summary>Shows the dialog for the regions of the user and returns the new ones, or null. Replaced by tests.</summary>
        internal Func<IReadOnlyList<(string Code, string Place)>, IReadOnlyList<(string Code, string Place)>> EditAwsRegions { get; set; } = regions =>
        {
            using FrmAwsRegions dialog = new(regions);
            return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.Regions : null;
        };

        private string SelectedAwsRegion => cboAwsRegion.SelectedIndex < 0 ? null : _awsRegionCodes[cboAwsRegion.SelectedIndex];

        private void ShowAwsRegions(string selected)
        {
            IEnumerable<string> codes = AwsRegions.Known.Concat(_customAwsRegions).Select(region => region.Code);
            // A region that was removed or came from elsewhere stays the default one until another is chosen.
            _awsRegionCodes = codes.Append(selected).Distinct().ToArray();

            Func<string, string, string> translate = new PluginResources().GetString;
            cboAwsRegion.Items.Clear();
            cboAwsRegion.Items.AddRange(_awsRegionCodes.Select(code => (object)AwsRegions.Describe(code, translate, _customAwsRegions)).ToArray());
            cboAwsRegion.SelectedIndex = Array.IndexOf(_awsRegionCodes, selected);
        }

        private void btnAwsRegions_Click(object sender, EventArgs e)
        {
            if (EditAwsRegions(_customAwsRegions) is not { } regions) return;
            _customAwsRegions = regions;
            ShowAwsRegions(SelectedAwsRegion ?? AwsRegions.Fallback);
            HasChanges = true;
        }

        public override void LoadRegistrySettings()
        {
            Type settingsType = typeof(OptRegistryConnectionsPage);
            RegistryLoader.RegistrySettings.TryGetValue(settingsType, out var settings);
            pageRegSettingsInstance = settings as OptRegistryConnectionsPage;

            // If registry settings don't exist, create a default instance to prevent null reference exceptions
            if (pageRegSettingsInstance == null)
            {
                pageRegSettingsInstance = new OptRegistryConnectionsPage();
                Logger.Instance.Log?.Debug("[ConnectionsPage.LoadRegistrySettings] pageRegSettingsInstance was null, created default instance");
            }

            RegistryLoader.Cleanup(settingsType);

            // ***
            // Disable controls based on the registry settings.
            //
            if (pageRegSettingsInstance.SingleClickOnConnectionOpensIt.IsSet)
                DisableControl(chkSingleClickOnConnectionOpensIt);

            if (pageRegSettingsInstance.SingleClickSwitchesToOpenConnection.IsSet)
                DisableControl(chkSingleClickOnOpenedConnectionSwitchesToIt);

            if (pageRegSettingsInstance.TrackActiveConnectionInConnectionTree.IsSet)
                DisableControl(chkConnectionTreeTrackActiveConnection);

            if (pageRegSettingsInstance.SetHostnameLikeDisplayName.IsSet)
                DisableControl(chkHostnameLikeDisplayName);

            if (pageRegSettingsInstance.UseFilterSearch.IsSet)
                DisableControl(chkUseFilterSearch);

            if (pageRegSettingsInstance.PlaceSearchBarAboveConnectionTree.IsSet)
                DisableControl(chkPlaceSearchBarAboveConnectionTree);

            if (pageRegSettingsInstance.DoNotTrimUsername.IsSet)
                DisableControl(chkDoNotTrimUsername);

            if (pageRegSettingsInstance.SlowClickRenameEnabled.IsSet)
                DisableControl(chkSlowClickRename);

            if (pageRegSettingsInstance.ShowServerStatus.IsSet)
                DisableControl(chkShowServerStatus);

            if (pageRegSettingsInstance.RdpReconnectionCount.IsSet)
                DisableControl(numRdpReconnectionCount);

            if (pageRegSettingsInstance.ConRDPOverallConnectionTimeout.IsSet)
                DisableControl(numRDPConTimeout);

            if (pageRegSettingsInstance.AutoSaveEveryMinutes.IsSet)
                DisableControl(numAutoSave);

            // Updates the visibility of the information label indicating whether registry settings are used.
            lblRegistrySettingsUsedInfo.Visible = ShowRegistrySettingsUsedInfo();
        }

        /// <summary>
        /// Checks if specific registry settings related to appearence page are used.
        /// </summary>
        public bool ShowRegistrySettingsUsedInfo()
        {
            return pageRegSettingsInstance.SingleClickOnConnectionOpensIt.IsSet
                || pageRegSettingsInstance.SingleClickSwitchesToOpenConnection.IsSet
                || pageRegSettingsInstance.TrackActiveConnectionInConnectionTree.IsSet
                || pageRegSettingsInstance.SetHostnameLikeDisplayName.IsSet
                || pageRegSettingsInstance.SlowClickRenameEnabled.IsSet
                || pageRegSettingsInstance.ShowServerStatus.IsSet
                || pageRegSettingsInstance.UseFilterSearch.IsSet
                || pageRegSettingsInstance.PlaceSearchBarAboveConnectionTree.IsSet
                || pageRegSettingsInstance.DoNotTrimUsername.IsSet
                || pageRegSettingsInstance.RdpReconnectionCount.IsSet
                || pageRegSettingsInstance.ConRDPOverallConnectionTimeout.IsSet
                || pageRegSettingsInstance.AutoSaveEveryMinutes.IsSet;
        }
    }
}