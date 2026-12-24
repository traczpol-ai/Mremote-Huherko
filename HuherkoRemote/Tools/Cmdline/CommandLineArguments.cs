using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace HuherkoRemote.Tools.Cmdline
{
    /// <summary>
    /// Builds a command line that Windows programs split into the same arguments again. They treat a backslash as
    /// an ordinary character unless a double quote follows it, see CommandLineToArgvW in the Windows documentation.
    /// </summary>
    public class CommandLineArguments
    {
        protected List<Argument> Arguments = [];

        public bool EscapeForShell { get; set; }

        #region Public Methods

        public void Add(string argument, bool forceQuotes = false)
        {
            Arguments.Add(new Argument(argument, false, forceQuotes));
        }

        public void Add(params string[] argumentArray)
        {
            foreach (string argument in argumentArray)
            {
                Add(argument);
            }
        }

        public void AddFileName(string fileName, bool forceQuotes = false)
        {
            Arguments.Add(new Argument(fileName, true, forceQuotes));
        }

        public override string ToString()
        {
            IEnumerable<string> argList = Arguments.Select(argument => ProcessArgument(argument, EscapeForShell));
            return string.Join(" ", argList.ToArray());
        }

        public IEnumerable<string> ToArgumentList()
        {
            return Arguments.Select(argument =>
                argument.IsFileName ? PrefixFileName(argument.Text) : argument.Text);
        }

        public static string PrefixFileName(string argument)
        {
            if (string.IsNullOrEmpty(argument))
                return argument;

            if (argument.StartsWith("-"))
                argument = ".\\" + argument;

            return argument;
        }

        /// <summary>Makes every double quote in the argument a literal one.</summary>
        public static string EscapeBackslashes(string argument)
        {
            if (string.IsNullOrEmpty(argument))
                return argument;

            StringBuilder escaped = new(argument.Length);
            int backslashes = 0;
            foreach (char character in argument)
            {
                // The backslashes before the quote count twice, and one more belongs to the quote.
                if (character == '"')
                    escaped.Append('\\', backslashes + 1);

                backslashes = character == '\\' ? backslashes + 1 : 0;
                escaped.Append(character);
            }

            return escaped.ToString();
        }

        /// <summary>Keeps backslashes at the end from acting on the double quote that is put after the argument.</summary>
        public static string EscapeBackslashesForTrailingQuote(string argument)
        {
            if (string.IsNullOrEmpty(argument))
                return argument;

            int backslashes = argument.Length - argument.TrimEnd('\\').Length;
            return argument + new string('\\', backslashes);
        }

        public static string QuoteArgument(string argument, bool forceQuotes = false)
        {
            if (!forceQuotes && !string.IsNullOrEmpty(argument) && argument.IndexOfAny([' ', '\t']) < 0)
            {
                return argument;
            }

            return "\"" + EscapeBackslashesForTrailingQuote(argument) + "\"";
        }

        /// <summary>Puts a caret before the characters that mean something to cmd.exe.</summary>
        public static string EscapeShellMetacharacters(string argument)
        {
            return string.IsNullOrEmpty(argument)
                ? argument
                : string.Concat(argument.Select(character =>
                    "()%!^\"<>&|".Contains(character) ? $"^{character}" : character.ToString()));
        }

        #endregion

        #region Protected Methods

        protected static string ProcessArgument(Argument argument, bool escapeForShell = false)
        {
            string text = argument.Text;

            if (argument.IsFileName)
            {
                text = PrefixFileName(text);
            }

            text = EscapeBackslashes(text);
            text = QuoteArgument(text, argument.ForceQuotes);
            if (escapeForShell)
            {
                text = EscapeShellMetacharacters(text);
            }

            return text;
        }

        #endregion

        #region Protected Classes

        protected class Argument(string text, bool isFileName = false, bool forceQuotes = false)
        {
            public string Text { get; set; } = text;
            public bool IsFileName { get; set; } = isFileName;
            public bool ForceQuotes { get; set; } = forceQuotes;
        }

        #endregion
    }
}