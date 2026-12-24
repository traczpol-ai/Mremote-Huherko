using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.UI.Forms.OptionsPages;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms.OptionsPages
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class OptionsThemePageTests : OptionsFormSetupAndTeardown
    {
        [Test]
        public void ThemePageLinkExistsInListView()
        {
            ListViewTester listViewTester = new("lstOptionPages", _optionsForm);
            Assert.That(listViewTester.Items[8].Text, Does.Match("Theme"));
        }

        [Test]
        public void ThemeIconShownInListView()
        {
            ListViewTester listViewTester = new("lstOptionPages", _optionsForm);
            Assert.That(listViewTester.Items[8].ImageList, Is.Not.Null);
        }

        [Test]
        public void SelectingThemePageLoadsSettings()
        {
            ListViewTester listViewTester = new("lstOptionPages", _optionsForm);
            listViewTester.Select("Theme");
            Button buttonTester = _optionsForm.FindControl<Button>("btnThemeNew");
            Assert.That(buttonTester.Text, Does.Match("New"));
        }

        [TestCase("en-US", "Button (hover): background")]
        [TestCase("de", "Button (hover): background")]
        [TestCase("pl", "Przycisk (wskazanie): tło")]
        [TestCase("ja-JP", "ボタン (ホバー): 背景")]
        public void ColorsAreNamedInTheLanguageOfTheProgram(string culture, string expected)
        {
            CultureInfo original = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);

                Assert.That(ThemePage.ColorKeyDisplayName("Button_Hover_Background"), Is.EqualTo(expected));
            }
            finally
            {
                CultureInfo.CurrentUICulture = original;
            }
        }

        [Test]
        public void EveryColorOfATypicalThemeHasAName()
        {
            IEnumerable<string> keys = HuherkoRemote.ColorMapTheme.ResourceManager
                .GetResourceSet(CultureInfo.InvariantCulture, true, false)
                .Cast<DictionaryEntry>()
                .Select(entry => (string)entry.Key);

            Assert.That(keys.Where(key => Language.ResourceManager.GetString("ThemeColor_" + key, CultureInfo.InvariantCulture) == null),
                Is.Empty);
        }
    }
}