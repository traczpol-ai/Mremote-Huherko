using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Properties;
using HuherkoRemote.Tree;
using HuherkoRemote.UI.Controls.ConnectionTree;
using HuherkoRemote.UI.Window;
using NUnit.Framework;
using WeifenLuo.WinFormsUI.Docking;


namespace HuherkoRemote.Tests.UI.Window
{
    [Apartment(ApartmentState.STA)]
    public class ConnectionTreeWindowTests
    {
        private ConnectionTreeWindow _connectionTreeWindow;

        [SetUp]
        public void Setup()
        {
            _connectionTreeWindow = new ConnectionTreeWindow(new DockContent());
        }

        [TearDown]
        public void Teardown()
        {
            _connectionTreeWindow.Close();
        }

        [Test, Apartment(ApartmentState.STA)]
        public void CanShowWindow()
        {
            _connectionTreeWindow.Show();
            Assert.That(_connectionTreeWindow.Visible);
        }

        [TestCase("en-US", "Search")]
        [TestCase("pl", "Szukaj")]
        public void TheSearchBoxHasNoClearButtonWhileItShowsThePrompt(string culture, string prompt)
        {
            CultureInfo original = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
                using ConnectionTreeWindow window = new(new DockContent());
                window.Show();
                window.ConnectionTree.Focus();
                PictureBox clearButton = window.txtSearch.Controls.OfType<PictureBox>().Single();

                Assert.That(window.txtSearch.Text, Is.EqualTo(prompt));
                Assert.That(clearButton.Visible, Is.False);

                window.txtSearch.Text = "server";
                Assert.That(clearButton.Visible, Is.True);

                // Changing the language keeps what the user typed.
                window.RefreshUiLanguage();
                Assert.That(window.txtSearch.Text, Is.EqualTo("server"));
            }
            finally
            {
                CultureInfo.CurrentUICulture = original;
            }
        }

        [Test]
        public void AClosedWindowNoLongerFollowsTheSettings()
        {
            new ConnectionTreeWindow(new DockContent()).Dispose();

            Assert.That(() => Settings.Default.UseFilterSearch = Settings.Default.UseFilterSearch, Throws.Nothing);
        }

        [Test, Apartment(ApartmentState.STA)]
        public void PreviousSessionsAreReopenedWhenAutomaticReconnectIsTicked()
        {
            // OptionsAdvancedPage.NoReconnect is the "Automatically try to reconnect when disconnected
            // from server" checkbox; it used to turn off reopening the previous sessions (#3178)
            List<IConnectionTreeDelegate> actions = PostSetupActions(reopenPreviousSessions: true, automaticReconnect: true, noReconnectSwitch: false);

            Assert.That(actions, Has.Some.InstanceOf<PreviousSessionOpener>());
        }

        [Test, Apartment(ApartmentState.STA)]
        public void NoReconnectSwitchSkipsThePreviousSessions()
        {
            List<IConnectionTreeDelegate> actions = PostSetupActions(reopenPreviousSessions: true, automaticReconnect: false, noReconnectSwitch: true);

            Assert.That(actions, Has.None.InstanceOf<PreviousSessionOpener>());
        }

        private static List<IConnectionTreeDelegate> PostSetupActions(bool reopenPreviousSessions, bool automaticReconnect, bool noReconnectSwitch)
        {
            bool originalReopenPreviousSessions = OptionsStartupExitPage.Default.OpenConsFromLastSession;
            bool originalNoReconnect = OptionsAdvancedPage.Default.NoReconnect;
            bool originalNoReconnectSwitch = Runtime.NoReconnectToPreviousSessions;
            try
            {
                OptionsStartupExitPage.Default.OpenConsFromLastSession = reopenPreviousSessions;
                OptionsAdvancedPage.Default.NoReconnect = automaticReconnect;
                Runtime.NoReconnectToPreviousSessions = noReconnectSwitch;

                using ConnectionTreeWindow window = new(new DockContent());
                return window.ConnectionTree.PostSetupActions.ToList();
            }
            finally
            {
                OptionsStartupExitPage.Default.OpenConsFromLastSession = originalReopenPreviousSessions;
                OptionsAdvancedPage.Default.NoReconnect = originalNoReconnect;
                Runtime.NoReconnectToPreviousSessions = originalNoReconnectSwitch;
            }
        }
    }
}