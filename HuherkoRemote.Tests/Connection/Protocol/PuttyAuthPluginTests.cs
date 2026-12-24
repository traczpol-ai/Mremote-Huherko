using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Tools.Cmdline;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol
{
    /// <summary>
    /// PuTTYNG's -auth-plugin option takes one argument: the command line of the plugin. There are two separate
    /// levels of quoting, and both are checked with CommandLineToArgvW: PuTTYNG's own arguments, and the
    /// arguments the plugin gets from the value of -auth-plugin.
    /// </summary>
    [TestFixture]
    public class PuttyAuthPluginTests
    {
        private const int Utf8 = 65001;
        private const string SimplePath = @"C:\Tools\AuthPlugin.exe";
        private const string PathWithSpaces = @"C:\Program Files\Auth Plugin\AuthPlugin.exe";

        [TestCase(ExternalCredentialProvider.VaultOpenbao, VaultOpenbaoSecretEngine.SSHOTP, true)]
        [TestCase(ExternalCredentialProvider.VaultOpenbao, VaultOpenbaoSecretEngine.Kv, false)]
        [TestCase(ExternalCredentialProvider.VaultOpenbao, VaultOpenbaoSecretEngine.LdapDynamic, false)]
        [TestCase(ExternalCredentialProvider.VaultOpenbao, VaultOpenbaoSecretEngine.LdapStatic, false)]
        [TestCase(ExternalCredentialProvider.None, VaultOpenbaoSecretEngine.SSHOTP, false)]
        [TestCase(ExternalCredentialProvider.OnePassword, VaultOpenbaoSecretEngine.SSHOTP, false)]
        [TestCase(ExternalCredentialProvider.DelineaSecretServer, VaultOpenbaoSecretEngine.SSHOTP, false)]
        [TestCase(ExternalCredentialProvider.ClickstudiosPasswordState, VaultOpenbaoSecretEngine.SSHOTP, false)]
        public void PluginIsUsedOnlyForVaultOpenbaoSshOtp(ExternalCredentialProvider provider, VaultOpenbaoSecretEngine engine, bool expected)
        {
            ConnectionInfo info = new() { ExternalCredentialProvider = provider, VaultOpenbaoSecretEngine = engine };

            Assert.That(PuttyBase.UsesSshOtpAuthPlugin(info), Is.EqualTo(expected));
        }

        [Test]
        public void OrdinaryConnectionUsesNoPlugin()
        {
            Assert.That(PuttyBase.UsesSshOtpAuthPlugin(new ConnectionInfo()), Is.False);
            Assert.That(PuttyBase.UsesSshOtpAuthPlugin(null), Is.False);
        }

        [TestCase("user", "pipe", "user --pipeName=pipe")]
        [TestCase(@"DOMAIN\user", "simple-name", @"DOMAIN\user --pipeName=simple-name")]
        [TestCase("user@example.test", "a_b.c", "user@example.test --pipeName=a_b.c")]
        [TestCase("john smith", "pipe", "\"john smith\" --pipeName=pipe")]
        [TestCase("user", "pipe name", "user \"--pipeName=pipe name\"")]
        [TestCase("", "pipe", "\"\" --pipeName=pipe")]
        [TestCase("a\"b", "pipe", "\"a\\\"b\" --pipeName=pipe")]
        [TestCase("a\\\"b", "pipe", "\"a\\\\\\\"b\" --pipeName=pipe")]
        [TestCase("a\\\\\"b", "pipe", "\"a\\\\\\\\\\\"b\" --pipeName=pipe")]
        [TestCase(@"DOMAIN\", "pipe", @"DOMAIN\ --pipeName=pipe")]
        [TestCase(@"a b\", "pipe", "\"a b\\\\\" --pipeName=pipe")]
        [TestCase(@"a b\\", "pipe", "\"a b\\\\\\\\\" --pipeName=pipe")]
        public void CommandLineHasExpectedQuoting(string username, string pipeName, string expectedArguments)
        {
            string commandLine = PuttyBase.BuildAuthPluginCommandLine(SimplePath, username, pipeName, Utf8);

            Assert.That(commandLine, Is.EqualTo($"\"{SimplePath}\" {expectedArguments}"));
        }

        [TestCase(SimplePath)]
        [TestCase(PathWithSpaces)]
        [TestCase(@"C:\Tools (x86) & 'more'\AuthPlugin.exe")]
        [TestCase(@"\\server\share name\AuthPlugin.exe")]
        [TestCase("C:\\U\u017Cytkownicy\\\u7528\u6237\\AuthPlugin.exe")]
        public void PluginPathIsQuotedAndReachesThePluginUnchanged(string path)
        {
            string commandLine = PuttyBase.BuildAuthPluginCommandLine(path, "user", "pipe", Utf8);

            Assert.That(commandLine, Does.StartWith($"\"{path}\" "));
            Assert.That(Split(commandLine), Is.EqualTo(new[] { path, "user", "--pipeName=pipe" }));
        }

        private static IEnumerable<string> Values()
        {
            yield return "user";
            yield return "john smith";
            yield return @"DOMAIN\user";
            yield return "user@example.test";
            yield return "first.last-name_1";
            yield return "";
            yield return "\"quoted\"";
            yield return "it's";
            yield return "x & | ; < > ^ % ! ( ) y";
            yield return "&calc.exe";
            yield return "%PATH%";
            yield return "tab\there";
            yield return "--output=C:\\file";
            yield return "-proxycmd cmd.exe -loghost";
            yield return "user\" --pipeName=other \"";
            yield return @"ends with backslashes\\\";
            yield return "za\u017C\u00F3\u0142\u0107 \u7528\u6237 \U0001F600";
            yield return "\uFF02 look-alike quote";
        }

        [TestCaseSource(nameof(Values))]
        public void UsernameIsOneArgumentOfThePlugin(string username)
        {
            string commandLine = PuttyBase.BuildAuthPluginCommandLine(PathWithSpaces, username, "pipe", Utf8);

            Assert.That(Split(commandLine), Is.EqualTo(new[] { PathWithSpaces, username, "--pipeName=pipe" }));
        }

        [TestCaseSource(nameof(Values))]
        public void PipeNameStaysInsideItsArgument(string pipeName)
        {
            string commandLine = PuttyBase.BuildAuthPluginCommandLine(PathWithSpaces, "user", pipeName, Utf8);

            Assert.That(Split(commandLine), Is.EqualTo(new[] { PathWithSpaces, "user", "--pipeName=" + pipeName }));
        }

        [Test]
        public void GeneratedPipeNameReachesThePlugin()
        {
            string pipeName = PuttyBase.CreateSecretPipeName();

            string commandLine = PuttyBase.BuildAuthPluginCommandLine(PathWithSpaces, "user", pipeName, Utf8);

            Assert.That(Split(commandLine), Is.EqualTo(new[] { PathWithSpaces, "user", "--pipeName=" + pipeName }));
        }

        [Test]
        public void EveryShortCombinationOfSpecialCharactersRoundTripsThroughBothLevels()
        {
            char[] alphabet = ['a', ' ', '\t', '"', '\\'];
            List<string> values = [""];
            List<string> previous = [""];
            for (int length = 1; length <= 4; length++)
            {
                previous = previous.SelectMany(value => alphabet.Select(c => value + c)).ToList();
                values.AddRange(previous);
            }

            List<string> failures = [];
            foreach (string value in values)
            {
                CommandLineArguments arguments = new() { EscapeForShell = false };
                PuttyBase.AddAuthPluginArguments(arguments, PathWithSpaces, value, value, Utf8);

                string[] putty = SplitPuttyArguments(arguments);
                if (putty.Length != 2 || !Split(putty[1]).SequenceEqual(new[] { PathWithSpaces, value, "--pipeName=" + value }))
                    failures.Add(value.Replace("\t", "\\t"));
            }

            Assert.That(values, Has.Count.EqualTo(781));
            Assert.That(failures, Is.Empty);
        }

        [TestCase("user")]
        [TestCase("john smith")]
        [TestCase(@"DOMAIN\user")]
        [TestCase("user@example.test")]
        [TestCase("a\"b & c\\")]
        public void PuttyReceivesOneArgumentAfterAuthPluginInItsPlace(string username)
        {
            CommandLineArguments arguments = new() { EscapeForShell = false };
            arguments.Add("-ssh");
            arguments.Add("-2");
            arguments.Add("-l", username);
            PuttyBase.AddAuthPluginArguments(arguments, PathWithSpaces, username, "pipe", Utf8);
            arguments.Add("-P", "22");
            arguments.Add("host.example.test");

            string commandLine = PuttyBase.BuildAuthPluginCommandLine(PathWithSpaces, username, "pipe", Utf8);
            Assert.That(SplitPuttyArguments(arguments), Is.EqualTo(new[]
            {
                "-ssh", "-2", "-l", username, "-auth-plugin", commandLine, "-P", "22", "host.example.test"
            }));
        }

        [Test]
        public void VeryLongPathAndUsernameAreKept()
        {
            string path = @"C:\" + string.Join(@"\", Enumerable.Repeat("long folder name", 500)) + @"\AuthPlugin.exe";
            string username = new string('u', 4000) + " " + new string('\\', 100);

            string commandLine = PuttyBase.BuildAuthPluginCommandLine(path, username, "pipe", Utf8);

            Assert.That(Split(commandLine), Is.EqualTo(new[] { path, username, "--pipeName=pipe" }));
        }

        // Fixed names, because these values must not become part of test names in the results.
        private static IEnumerable<TestCaseData> ForbiddenValues()
        {
            yield return new TestCaseData("secret-marker\r").SetName("RejectedValue_CarriageReturn");
            yield return new TestCaseData("secret-marker\nsecond line").SetName("RejectedValue_LineFeed");
            yield return new TestCaseData("secret-marker\0hidden").SetName("RejectedValue_Null");
            yield return new TestCaseData("secret-marker\uD800").SetName("RejectedValue_LoneSurrogate");
        }

        [TestCaseSource(nameof(ForbiddenValues))]
        public void LineBreaksNullAndBrokenCharactersAreRejectedWithoutShowingTheValue(string value)
        {
            Action[] calls =
            [
                () => PuttyBase.BuildAuthPluginCommandLine(value, "user", "pipe", Utf8),
                () => PuttyBase.BuildAuthPluginCommandLine(SimplePath, value, "pipe", Utf8),
                () => PuttyBase.BuildAuthPluginCommandLine(SimplePath, "user", value, Utf8)
            ];

            foreach (Action call in calls)
            {
                ArgumentException exception = Assert.Throws<ArgumentException>(() => call());
                Assert.That(exception.Message, Does.Not.Contain("secret-marker"));
            }
        }

        [TestCase("")]
        [TestCase("C:\\a\" b.exe")]
        public void UnusablePluginPathIsRejected(string path)
        {
            Assert.Throws<ArgumentException>(() => PuttyBase.BuildAuthPluginCommandLine(path, "user", "pipe", Utf8));
        }

        [Test]
        public void NothingIsAddedWhenAValueIsRejected()
        {
            CommandLineArguments arguments = new() { EscapeForShell = false };

            Assert.Throws<ArgumentException>(() => PuttyBase.AddAuthPluginArguments(arguments, SimplePath, "a\nb", "pipe", Utf8));
            Assert.That(arguments.ToString(), Is.Empty);
        }

        [TestCase(1250, "za\u017C\u00F3\u0142\u0107")]
        [TestCase(1252, "andr\u00E9")]
        [TestCase(932, "\u7528")]
        [TestCase(20127, "user")]
        public void CharactersOfTheSystemCodePageAreAccepted(int codePage, string username)
        {
            string commandLine = PuttyBase.BuildAuthPluginCommandLine(SimplePath, username, "pipe", codePage);

            Assert.That(Split(commandLine)[1], Is.EqualTo(username));
        }

        // U+FF02 and U+FF3C would become a quotation mark and a backslash by "best fit" mapping.
        [TestCase(1250, "a\uFF02b")]
        [TestCase(1252, "a\uFF02b")]
        [TestCase(1252, "a\uFF3Cb")]
        [TestCase(1252, "a\u0142b")]
        [TestCase(1250, "\u7528\u6237")]
        [TestCase(20127, "andr\u00E9")]
        public void CharactersOutsideTheSystemCodePageAreRejected(int codePage, string username)
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(
                () => PuttyBase.BuildAuthPluginCommandLine(SimplePath, username, "pipe", codePage));

            Assert.That(exception.Message, Does.Contain("user name").And.Not.Contain(username));
        }

        [Test]
        public void SystemCodePageCanBeUsed()
        {
            int codePage = PuttyBase.GetSystemAnsiCodePage();

            Assert.That(codePage, Is.GreaterThan(0));
            Assert.That(PuttyBase.BuildAuthPluginCommandLine(PathWithSpaces, "user", "pipe", codePage),
                Is.EqualTo($"\"{PathWithSpaces}\" user --pipeName=pipe"));
        }

        // The arguments as PuTTYNG gets them, without the program name.
        private static string[] SplitPuttyArguments(CommandLineArguments arguments) =>
            Split("PuTTYNG.exe " + arguments).Skip(1).ToArray();

        private static string[] Split(string commandLine)
        {
            IntPtr arguments = CommandLineToArgvW(commandLine, out int count);
            if (arguments == IntPtr.Zero)
                throw new Win32Exception();

            try
            {
                return Enumerable.Range(0, count)
                    .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(arguments, i * IntPtr.Size)))
                    .ToArray();
            }
            finally
            {
                LocalFree(arguments);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);
    }
}
