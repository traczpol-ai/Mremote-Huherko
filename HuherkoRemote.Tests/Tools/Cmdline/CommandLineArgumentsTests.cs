using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using HuherkoRemote.Tools.Cmdline;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools.Cmdline
{
    /// <summary>
    /// A space and a tab both separate arguments on a Windows command line (the C runtime, CommandLineToArgvW
    /// and PuTTY agree on this), so an argument that contains either of them has to stay one argument.
    /// </summary>
    [TestFixture]
    public class CommandLineArgumentsTests
    {
        [TestCase("a\tb", "\"a\tb\"")]
        [TestCase("\tb", "\"\tb\"")]
        [TestCase("a\t", "\"a\t\"")]
        [TestCase("a b", "\"a b\"")]
        [TestCase("a\\\tb\\", "\"a\\\tb\\\\\"")]
        [TestCase("", "\"\"")]
        [TestCase("ab", "ab")]
        [TestCase("C:\\Tools\\", "C:\\Tools\\")]
        public void QuoteArgumentQuotesOnlyWhenNeeded(string argument, string expected)
        {
            Assert.That(CommandLineArguments.QuoteArgument(argument), Is.EqualTo(expected));
        }

        [TestCase("user\tname")]
        [TestCase("user\t-proxycmd\tcalc.exe")]
        [TestCase("\t")]
        [TestCase(" \t ")]
        [TestCase("a\t\"b")]
        [TestCase("a\"\t-x")]
        [TestCase("a\\\"\t-x")]
        [TestCase("a\t\\")]
        [TestCase("a\t\\\\")]
        [TestCase("user name")]
        [TestCase("a\"b")]
        [TestCase("a\\")]
        [TestCase("")]
        public void ValueStaysOneUnchangedArgument(string value)
        {
            CommandLineArguments arguments = new() { EscapeForShell = false };
            arguments.Add("-l", value);
            arguments.Add("host");

            Assert.That(Split(arguments.ToString()), Is.EqualTo(new[] { "-l", value, "host" }));
        }

        [Test]
        public void FileNameWithTabStaysOneArgument()
        {
            CommandLineArguments arguments = new() { EscapeForShell = false };
            arguments.AddFileName("-a\tb.txt");

            Assert.That(Split(arguments.ToString()), Is.EqualTo(new[] { ".\\-a\tb.txt" }));
        }

        [Test]
        public void ShellEscapingKeepsQuotesAroundTab()
        {
            CommandLineArguments arguments = new() { EscapeForShell = true };
            arguments.Add("a\t&b");

            Assert.That(arguments.ToString(), Is.EqualTo("^\"a\t^&b^\""));
        }

        [TestCase("a\"b", "a\\\"b")]
        [TestCase("a\\\"", "a\\\\\\\"")]
        [TestCase("a\\b\\", "a\\b\\")]
        [TestCase("\"\"", "\\\"\\\"")]
        [TestCase(null, null)]
        public void QuotesInAnArgumentAreEscaped(string argument, string expected)
        {
            Assert.That(CommandLineArguments.EscapeBackslashes(argument), Is.EqualTo(expected));
        }

        [TestCase("a\\", "a\\\\")]
        [TestCase("\\a", "\\a")]
        [TestCase("", "")]
        public void BackslashesAtTheEndAreDoubled(string argument, string expected)
        {
            Assert.That(CommandLineArguments.EscapeBackslashesForTrailingQuote(argument), Is.EqualTo(expected));
        }

        [Test]
        public void EveryCharacterThatMeansSomethingToTheShellIsEscaped()
        {
            Assert.That(CommandLineArguments.EscapeShellMetacharacters("a ()%!^\"<>&|-b"),
                Is.EqualTo("a ^(^)^%^!^^^\"^<^>^&^|-b"));
        }

        private static string[] Split(string commandLine)
        {
            // The program name is split by different rules, so a fixed one is put first and dropped again.
            IntPtr argv = CommandLineToArgvW("program.exe " + commandLine, out int count);
            if (argv == IntPtr.Zero)
                throw new Win32Exception();

            try
            {
                string[] result = new string[count - 1];
                for (int i = 1; i < count; i++)
                    result[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
                return result;
            }
            finally
            {
                LocalFree(argv);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(string commandLine, out int argumentCount);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);
    }
}
