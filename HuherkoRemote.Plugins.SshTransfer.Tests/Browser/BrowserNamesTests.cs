using System;
using System.IO;
using HuherkoRemote.Plugins.SshTransfer.Browser;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Browser;

[TestFixture]
public class BrowserNamesTests
{
    [TestCase("report.txt")]
    [TestCase(".profile")]
    [TestCase("a..b")]
    [TestCase(" leading space")]
    [TestCase("zażółć.txt")]
    [TestCase("console.log")]
    [TestCase("COM10")]
    [TestCase("x.NUL")]
    public void AnOrdinaryNameIsSafe(string name) => Assert.That(LocalName.IsSafe(name), Is.True);

    [TestCase("")]
    [TestCase(".")]
    [TestCase("..")]
    [TestCase("...")]
    [TestCase("../evil")]
    [TestCase("..\\evil")]
    [TestCase("a/b")]
    [TestCase("a\\b")]
    [TestCase("\\\\server\\share")]
    [TestCase("C:")]
    [TestCase("C:\\evil")]
    [TestCase("file.txt:stream")]
    [TestCase("file.txt::$DATA")]
    [TestCase("trailing.")]
    [TestCase("trailing ")]
    [TestCase("line\nbreak")]
    [TestCase("zero\0")]
    [TestCase("what?")]
    [TestCase("a*")]
    [TestCase("a|b")]
    [TestCase("\"a\"")]
    [TestCase("<a>")]
    [TestCase("NUL")]
    [TestCase("nul.txt")]
    [TestCase("NUL .txt")]
    [TestCase("con.tar.gz")]
    [TestCase("COM1")]
    [TestCase("lpt9.log")]
    [TestCase("COM\u00B9")]
    [TestCase("CONIN$")]
    public void ANameWithAnotherMeaningOnWindowsIsNotSafe(string name)
    {
        Assert.That(LocalName.IsSafe(name), Is.False);
        Assert.Throws<IOException>(() => LocalName.Combine(Path.GetTempPath(), name));
    }

    [Test]
    public void AVeryLongNameIsNotSafe()
    {
        Assert.That(LocalName.IsSafe(new string('a', 255)), Is.True);
        Assert.That(LocalName.IsSafe(new string('a', 256)), Is.False);
    }

    [TestCase(@"C:\")]
    [TestCase(@"C:\folder")]
    [TestCase(@"C:\folder\")]
    [TestCase(@"\\server\share")]
    public void ASafeNameIsDirectlyInTheFolder(string folder) =>
        Assert.That(LocalName.Combine(folder, "file"), Is.EqualTo(folder.TrimEnd('\\') + @"\file"));

    [TestCase("/", "a", "/a")]
    [TestCase("/home", "a", "/home/a")]
    [TestCase("/home/", "a\\b", "/home/a\\b")]
    public void ARemoteNameIsAddedToItsFolder(string folder, string name, string expected) =>
        Assert.That(RemotePath.Combine(folder, name), Is.EqualTo(expected));

    [TestCase("")]
    [TestCase(".")]
    [TestCase("..")]
    [TestCase("a/b")]
    [TestCase("/")]
    [TestCase("a\0")]
    public void ARemoteNameCannotLeadElsewhere(string name) =>
        Assert.Throws<ArgumentException>(() => RemotePath.Combine("/home", name));

    [TestCase("/home/user", "/home")]
    [TestCase("/home/user/", "/home")]
    [TestCase("/home", "/")]
    [TestCase("/", "/")]
    public void TheParentOfARemoteFolder(string path, string expected) =>
        Assert.That(RemotePath.Parent(path), Is.EqualTo(expected));

    [Test]
    public void CharactersThatChangeTheTextAroundThemAreNotShown()
    {
        Assert.That(DisplayText.Clean("a\u202Egnp.exe"), Is.EqualTo("a\uFFFDgnp.exe"));
        Assert.That(DisplayText.Clean("a\r\nb"), Is.EqualTo("a\uFFFD\uFFFDb"));
        Assert.That(DisplayText.Clean("zażółć \U0001F600"), Is.EqualTo("zażółć \U0001F600"));
        Assert.That(DisplayText.Clean("\uD800"), Is.EqualTo("\uFFFD"));
    }

    [Test]
    [SetCulture("en-US")]
    public void SizesAreShort()
    {
        Assert.That(DisplayText.Size(0), Is.EqualTo("0 B"));
        Assert.That(DisplayText.Size(1023), Is.EqualTo("1,023 B"));
        Assert.That(DisplayText.Size(1536), Is.EqualTo("1.5 KB"));
        Assert.That(DisplayText.Size(5L << 30), Is.EqualTo("5.0 GB"));
        Assert.That(DisplayText.Size(long.MaxValue), Is.EqualTo("8.0 EB"));
    }
}
