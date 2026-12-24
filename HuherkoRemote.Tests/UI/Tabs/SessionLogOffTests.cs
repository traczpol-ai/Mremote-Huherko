using System.Windows.Forms;
using HuherkoRemote.Properties;
using HuherkoRemote.UI.Tabs;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Tabs
{
    [TestFixture]
    [NonParallelizable]
    public class SessionLogOffTests
    {
        private bool _originalConfirm;

        [SetUp]
        public void SetUp()
        {
            _originalConfirm = OptionsAdvancedPage.Default.ConfirmSessionLogOff;
            OptionsAdvancedPage.Default.ConfirmSessionLogOff = true;
        }

        [TearDown]
        public void TearDown()
        {
            OptionsAdvancedPage.Default.ConfirmSessionLogOff = _originalConfirm;
        }

        [Test]
        public void Yes_LogsOffAndKeepsAsking()
        {
            bool proceed = SessionLogOff.ApplyConfirmation(OptionsAdvancedPage.Default, DialogResult.Yes, dontAskAgain: false);

            Assert.That(proceed, Is.True);
            Assert.That(OptionsAdvancedPage.Default.ConfirmSessionLogOff, Is.True);
        }

        [Test]
        public void YesWithDontAskAgain_LogsOffAndStopsAsking()
        {
            bool proceed = SessionLogOff.ApplyConfirmation(OptionsAdvancedPage.Default, DialogResult.Yes, dontAskAgain: true);

            Assert.That(proceed, Is.True);
            Assert.That(OptionsAdvancedPage.Default.ConfirmSessionLogOff, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void No_DoesNotLogOffAndKeepsAsking(bool dontAskAgain)
        {
            // Someone who answers No wants to be asked; "Don't ask again" only counts with Yes.
            bool proceed = SessionLogOff.ApplyConfirmation(OptionsAdvancedPage.Default, DialogResult.No, dontAskAgain);

            Assert.That(proceed, Is.False);
            Assert.That(OptionsAdvancedPage.Default.ConfirmSessionLogOff, Is.True);
        }
    }
}
