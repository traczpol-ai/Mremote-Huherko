using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Resources;
using System.Text.RegularExpressions;
using HuherkoRemote.Resources.Language;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

public class PolishTranslationTests
{
    [TestCase(nameof(Language._Sessions))]
    [TestCase(nameof(Language.NextSession))]
    [TestCase(nameof(Language.PreviousSession))]
    [TestCase(nameof(Language.JumpToSession))]
    [TestCase(nameof(Language.Color))]
    [TestCase(nameof(Language.TabColor))]
    [TestCase(nameof(Language.ConnectionFrameColor))]
    [TestCase(nameof(Language.AboutVersion))]
    [TestCase(nameof(Language.SaveOptionsBeforeClosing))]
    [TestCase(nameof(Language.StartFullScreen))]
    [TestCase(nameof(Language.DisableRefocus))]
    [TestCase(nameof(Language.AskProfilePasswordAtStartup))]
    [TestCase(nameof(Language.Enable))]
    [TestCase(nameof(Language.BackupToFile))]
    [TestCase(nameof(Language.OnExit))]
    [TestCase(nameof(Language.UseDpapiProtection))]
    [TestCase(nameof(Language.Plugin))]
    [TestCase("Plugins")]
    [TestCase("PluginsPageDescription")]
    [TestCase("PluginsPageFolder")]
    [TestCase("PluginsPageFolderNotFound")]
    [TestCase("RefreshView")]
    public void TheTextIsTranslated(string key)
    {
        Assert.That(Texts("pl"), Does.ContainKey(key));
        Assert.That(Texts("pl")[key], Is.Not.EqualTo(Texts("")[key]));
    }

    // Text with other placeholders than the English one shows wrong values, or fails to be formatted.
    [Test]
    public void TranslationsKeepThePlaceholders()
    {
        Dictionary<string, string> english = Texts("");

        Assert.That(Texts("pl").Where(text => !Placeholders(text.Value).SetEquals(Placeholders(english[text.Key]))).Select(text => text.Key),
            Is.Empty);
    }

    private static HashSet<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{\d+").Select(match => match.Value).ToHashSet();

    private static Dictionary<string, string> Texts(string culture)
    {
        ResourceSet texts = Language.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo(culture), true, false);
        return texts.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => entry.Value as string ?? string.Empty);
    }
}
