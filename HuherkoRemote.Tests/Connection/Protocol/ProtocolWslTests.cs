using HuherkoRemote.Connection.Protocol.WSL;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

// wsl.exe splits its command line at spaces and tabs and does not understand quoted -d and -u values.
// The Hostname and Username fields come from the connections file, so a value with whitespace used to add
// wsl.exe options or a command to run. Nothing is started by these tests.
[TestFixture]
public class ProtocolWslTests
{
    [TestCase("", "", "")]
    [TestCase(null, null, "")]
    [TestCase("Ubuntu", "", "-d Ubuntu")]
    [TestCase("", "john", "-u john")]
    [TestCase("Ubuntu-22.04", "john", "-d Ubuntu-22.04 -u john")]
    [TestCase("docker-desktop", @"DOMAIN\john", @"-d docker-desktop -u DOMAIN\john")]
    [TestCase("  Ubuntu  ", "  john  ", "-d Ubuntu -u john")]
    [TestCase("   ", "   ", "")]
    [TestCase("localhost", "", "")]
    [TestCase("LocalHost", "john", "-u john")]
    public void AllowedValuesArePassedUnquoted(string hostname, string username, string expected)
    {
        bool built = ProtocolWSL.TryBuildWslArguments(hostname, username, out string arguments, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.True);
            Assert.That(arguments, Is.EqualTo(expected));
            Assert.That(error, Is.Empty);
        });
    }

    [TestCase("Ubuntu -e id")]
    [TestCase("Ubuntu\t-e\tid")]
    [TestCase("Ubuntu -- id")]
    [TestCase("Ubuntu id")]
    [TestCase("Ubuntu\nid")]
    [TestCase("Ubuntu\rid")]
    [TestCase("Ubuntu\u00A0id")]
    [TestCase("Ubu\0ntu")]
    public void HostnameWithWhitespaceOrControlCharacterIsRejected(string hostname)
    {
        AssertRejected(hostname, "john", "hostname");
    }

    [TestCase("root -e id")]
    [TestCase("root\t-e\tid")]
    [TestCase("root -- id")]
    [TestCase("john id")]
    [TestCase("john\nid")]
    [TestCase("john\rid")]
    [TestCase("jo\0hn")]
    public void UsernameWithWhitespaceOrControlCharacterIsRejected(string username)
    {
        AssertRejected("Ubuntu", username, "username");
    }

    [Test]
    public void UsernameIsCheckedWhenTheDefaultDistributionIsUsed()
    {
        AssertRejected("localhost", "root -e id", "username");
    }

    [Test]
    public void ErrorDoesNotRepeatTheValue()
    {
        ProtocolWSL.TryBuildWslArguments("Ubuntu\r\nInjected-Log-Line", "", out _, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(error, Does.Not.Contain("Injected-Log-Line"));
            Assert.That(error, Does.Not.Contain("\n"));
        });
    }

    private static void AssertRejected(string hostname, string username, string expectedInError)
    {
        bool built = ProtocolWSL.TryBuildWslArguments(hostname, username, out string arguments, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.False);
            Assert.That(arguments, Is.Empty);
            Assert.That(error, Does.Contain(expectedInError));
        });
    }
}
