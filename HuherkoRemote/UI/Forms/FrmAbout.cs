using System;
using System.Diagnostics;
using System.Windows.Forms;
using HuherkoRemote.App.Info;
using HuherkoRemote.Themes;
using HuherkoRemote.Resources.Language;
using System.Reflection;
using HuherkoRemote.Properties;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HuherkoRemote.UI.Window;
using HuherkoRemote.Tools;
using HuherkoRemote.App;
using HuherkoRemote.Messages;

namespace HuherkoRemote.UI.Forms
{
    [SupportedOSPlatform("windows")]
    public partial class frmAbout : BaseWindow
    {
        public static frmAbout Instance { get; set; } = new frmAbout();

        public frmAbout()
        {
            InitializeComponent();
            Icon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.UIAboutBox_16x);
            ThemeManager.getInstance().SubscribeUntilDisposed(this, ApplyTheme);
            ApplyLanguage();
            ApplyTheme();
        }

        private void ApplyLanguage()
        {
            lblLicense.Text = Language.ReleasedUnderGPL;
            base.Text = Language.MenuItem_About;
            TabText = Language.MenuItem_About;
            llChangelog.Text = Language.Changelog;
            llCredits.Text = Language.Credits;
            llLicense.Text = Language.License;
            llSource.Text = string.Format(Language.SourceCode, GeneralAppInfo.SourceCommit[..Math.Min(8, GeneralAppInfo.SourceCommit.Length)]);
            lblCopyright.Text = GeneralAppInfo.Copyright;
            lblOrigin.Text = Language.AboutOrigin;
            lblVersion.Text = string.Format(Language.AboutVersion, GeneralAppInfo.ApplicationVersion);
            AddPortableString();
        }

        [Conditional("PORTABLE")]
        private void AddPortableString() => lblTitle.Text += $@" {Language.PortableEdition}";

        // Apply the dark/light title bar before the window is shown to avoid a white flash.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
        }

        private new void ApplyTheme()
        {
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
            if (!ThemeManager.getInstance().ThemingActive) return;
            if (!ThemeManager.getInstance().ActiveAndExtended) return;
            pnlBottom.BackColor = ThemeManager.getInstance().ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
            pnlBottom.ForeColor = ThemeManager.getInstance().ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            
            // Don't cancel close when shown in DockPanel
            // This allows the tab to close properly without showing connection close dialog
        }

        private void llLicense_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            OpenUrl(GeneralAppInfo.UrlLicense);
            Close();
        }

        private void llChangelog_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            OpenUrl(GeneralAppInfo.UrlChangelog);
            Close();
        }

        private void llCredits_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            OpenUrl(GeneralAppInfo.UrlCredits);
            Close();
        }

        private void llSource_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            OpenUrl(GeneralAppInfo.UrlSource);
            Close();
        }

        private static void OpenUrl(string url)
        {
            // Validate URL format to prevent injection
            if (string.IsNullOrWhiteSpace(url))
                return;
            
            // Basic URL validation - ensure it starts with http:// or https://
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                // Invalid URL format - don't try to open it
                return;
            }
            
            try
            {
                // Use the standard .NET approach for opening URLs securely
                // UseShellExecute=true delegates to the OS default handler
                var startInfo = new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                };
                Process.Start(startInfo);
            }
            catch
            {
                // Fallback for older .NET Core versions with bug: https://github.com/dotnet/corefx/issues/10361
                // Use platform-specific URL launchers
                try
                {
                    if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    {
                        // Use rundll32 with url.dll as fallback
                        var startInfo = new ProcessStartInfo
                        {
                            FileName = SystemPrograms.RunDll32,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        startInfo.ArgumentList.Add("url.dll,FileProtocolHandler");
                        startInfo.ArgumentList.Add(url);
                        Process.Start(startInfo);
                    }
                    else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                    {
                        var startInfo = new ProcessStartInfo
                        {
                            FileName = "xdg-open",
                            UseShellExecute = false
                        };
                        startInfo.ArgumentList.Add(url);
                        Process.Start(startInfo);
                    }
                    else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                    {
                        var startInfo = new ProcessStartInfo
                        {
                            FileName = "open",
                            UseShellExecute = false
                        };
                        startInfo.ArgumentList.Add(url);
                        Process.Start(startInfo);
                    }
                }
                catch
                {
                    // Unable to open URL - notify the user
                    Runtime.MessageCollector?.AddMessage(MessageClass.WarningMsg, 
                        "Unable to open URL in browser. Please open manually: " + url, true);
                }
            }
        }
    }
}