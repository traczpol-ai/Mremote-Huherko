using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tools.Cmdline;

namespace HuherkoRemote.Tools
{
    [SupportedOSPlatform("windows")]
    public class ExternalToolArgumentParser(ConnectionInfo connectionInfo)
    {
        private readonly ConnectionInfo _connectionInfo = connectionInfo;

        public string ParseArguments(string input)
        {
            return Parse(input, null);
        }

        /// <summary>
        /// Expands <paramref name="input"/> into separate arguments. The template is split while the
        /// connection values are still replaced by markers, so a value cannot add, remove or join
        /// arguments. Variables written as %-NAME% or %!NAME% and environment variables are expanded
        /// before the split, as before.
        /// </summary>
        internal List<string> ParseToArgumentList(string input, Func<string, List<string>> split)
        {
            List<string> values = [];
            return split(Parse(input, values))
                   .Select(argument => RestoreValues(argument, values))
                   .Where(argument => !string.IsNullOrWhiteSpace(argument))
                   .ToList();
        }

        /// <summary>
        /// Expands <paramref name="input"/> into one command line, the same text as
        /// <see cref="ParseArguments"/> returns.
        /// </summary>
        /// <exception cref="ArgumentException">A connection value would change how the program splits
        /// the command line into arguments. The message does not contain the value.</exception>
        internal string ParseCommandLine(string input)
        {
            List<string> values = [];
            string marked = Parse(input, values);
            string commandLine = RestoreValues(marked, values);

            if (values.Count > 0 &&
                !SplitAsWindows(commandLine).SequenceEqual(SplitAsWindows(marked).Select(argument => RestoreValues(argument, values))))
            {
                throw new ArgumentException(
                    "A connection value contains a quotation mark, a space outside quotation marks or a trailing backslash " +
                    "that would change the arguments of the external tool. The tool was not started. " +
                    "If the value contains spaces, put its variable in quotation marks.");
            }

            return commandLine;
        }

        /// <summary>
        /// Expands <paramref name="input"/> into the command line of a program whose arguments cmd.exe reads, which is cmd.exe
        /// itself or a batch file. For any other program the result is false.
        /// </summary>
        /// <exception cref="ArgumentException">A value cannot be passed to cmd.exe. The message does not contain it.</exception>
        internal bool TryParseForCmd(string input, string program, string workingFolder, out string commandLine)
        {
            commandLine = null;
            bool isBatchFile = CmdCommandLine.IsBatchFile(program);
            if (!isBatchFile && !CmdCommandLine.IsCmd(program)) return false;

            List<CmdCommandLine.Value> values = [];
            string template = PerformReplacements(input, BuildReplacementList(input, null, values));
            commandLine = isBatchFile ? CmdCommandLine.ForBatchFile(template, values) : CmdCommandLine.ForCmd(template, values, workingFolder);
            return true;
        }

        private string Parse(string input, List<string> protectedValues)
        {
            List<Replacement> replacements = BuildReplacementList(input, protectedValues);
            return PerformReplacements(input, replacements);
        }

        // Private use characters: neither whitespace nor quotation marks, so splitting leaves a marker whole.
        private static readonly Regex ValueMarker = new("\uE000([0-9]+)\uE001");

        private static string RestoreValues(string text, List<string> values)
        {
            return ValueMarker.Replace(text, match =>
                int.TryParse(match.Groups[1].Value, out int index) && index < values.Count ? values[index] : match.Value);
        }

        internal static string[] SplitAsWindows(string commandLine)
        {
            // The first token follows other rules (program name), so a placeholder one is put in front.
            IntPtr argv = CommandLineToArgvW("x " + commandLine, out int count);
            if (argv == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            try
            {
                string[] arguments = new string[count - 1];
                for (int i = 1; i < count; i++)
                    arguments[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size)) ?? string.Empty;
                return arguments;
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

        private List<Replacement> BuildReplacementList(string input, List<string> protectedValues, List<CmdCommandLine.Value> cmdValues = null)
        {
            int index = 0;
            List<Replacement> replacements = new();
            do
            {
                int tokenStart = input.IndexOf("%", index, StringComparison.InvariantCulture);
                if (tokenStart == -1)
                    break;

                int tokenEnd = input.IndexOf("%", tokenStart + 1, StringComparison.InvariantCulture);
                if (tokenEnd == -1)
                    break;

                int tokenLength = tokenEnd - tokenStart + 1;
                int variableNameStart = tokenStart + 1;
                int variableNameLength = tokenLength - 2;
                bool isEnvironmentVariable = false;
                string variableName = "";

                if (tokenStart > 0)
                {
                    char tokenStartPrefix = input.Substring(tokenStart - 1, 1).ToCharArray()[0];
                    char tokenEndPrefix = input.Substring(tokenEnd - 1, 1).ToCharArray()[0];

                    if (tokenStartPrefix == '\\' && tokenEndPrefix == '\\')
                    {
                        isEnvironmentVariable = true;

                        // Add the first backslash to the token
                        tokenStart--;
                        tokenLength++;

                        // Remove the last backslash from the name
                        variableNameLength--;
                    }
                    else if (tokenStartPrefix == '^' && tokenEndPrefix == '^')
                    {
                        // Add the first caret to the token
                        tokenStart--;
                        tokenLength++;

                        // Remove the last caret from the name
                        variableNameLength--;

                        variableName = input.Substring(variableNameStart, variableNameLength);
                        replacements.Add(new Replacement(tokenStart, tokenLength, $"%{variableName}%"));

                        index = tokenEnd;
                        continue;
                    }
                }

                string token = input.Substring(tokenStart, tokenLength);

                EscapeType escape = DetermineEscapeType(token);

                if (escape != EscapeType.All)
                {
                    // Remove the escape character from the name
                    variableNameStart++;
                    variableNameLength--;
                }

                if (variableNameLength == 0)
                {
                    index = tokenEnd;
                    continue;
                }

                variableName = input.Substring(variableNameStart, variableNameLength);

                string replacementValue = token;
                if (!isEnvironmentVariable)
                {
                    replacementValue = GetVariableReplacement(variableName, token);
                }

                bool haveReplacement = false;
                bool isConnectionValue = false;

                if (replacementValue != token)
                {
                    haveReplacement = true;
                    isConnectionValue = true;
                }
                else
                {
                    replacementValue = Environment.GetEnvironmentVariable(variableName);
                    if (replacementValue != null)
                        haveReplacement = true;
                }

                if (haveReplacement && cmdValues != null)
                {
                    CmdCommandLine.ValueKind kind = escape switch
                    {
                        EscapeType.None => CmdCommandLine.ValueKind.CommandLine,
                        EscapeType.All when isConnectionValue => CmdCommandLine.ValueKind.Argument,
                        _ => CmdCommandLine.ValueKind.Arguments
                    };
                    replacements.Add(new Replacement(tokenStart, tokenLength, CmdCommandLine.MarkerOf(cmdValues.Count)));
                    cmdValues.Add(new CmdCommandLine.Value(replacementValue ?? "", kind));
                    index = tokenEnd + 1;
                }
                else if (haveReplacement)
                {
                    char trailing = tokenEnd + 2 <= input.Length
                        ? input.Substring(tokenEnd + 1, 1).ToCharArray()[0]
                        : '\0';

                    if (escape == EscapeType.All)
                    {
                        replacementValue = CommandLineArguments.EscapeBackslashes(replacementValue);
                        if (trailing == '\'')
                            replacementValue = CommandLineArguments.EscapeBackslashesForTrailingQuote(replacementValue);
                    }

                    if (escape == EscapeType.All || escape == EscapeType.ShellMetacharacters)
                        replacementValue = CommandLineArguments.EscapeShellMetacharacters(replacementValue);

                    if (protectedValues != null && isConnectionValue && escape == EscapeType.All &&
                        !string.IsNullOrEmpty(replacementValue))
                    {
                        protectedValues.Add(replacementValue);
                        replacementValue = $"\uE000{protectedValues.Count - 1}\uE001";
                    }

                    replacements.Add(new Replacement(tokenStart, tokenLength, replacementValue));
                    index = tokenEnd + 1;
                }
                else
                {
                    index = tokenEnd;
                }
            } while (true);

            return replacements;
        }

        private EscapeType DetermineEscapeType(string token)
        {
            EscapeType escape = EscapeType.All;
            char prefix = token[1];
            switch (prefix)
            {
                case '-':
                    escape = EscapeType.ShellMetacharacters;
                    break;
                case '!':
                    escape = EscapeType.None;
                    break;
            }

            return escape;
        }

        private string GetVariableReplacement(string variable, string original)
        {
            string replacement = "";
            if (_connectionInfo == null) return replacement;
            switch (variable.ToLowerInvariant())
            {
                case "name":
                    replacement = _connectionInfo.Name;
                    break;
                case "hostname":
                    replacement = _connectionInfo.Hostname;
                    break;
                case "port":
                    replacement = Convert.ToString(_connectionInfo.Port);
                    break;
                case "username":
                    replacement = _connectionInfo.Username;
                    if (string.IsNullOrEmpty(replacement))
                        if (Properties.OptionsCredentialsPage.Default.EmptyCredentials == "windows")
                            replacement = Environment.UserName;
                        else if (Properties.OptionsCredentialsPage.Default.EmptyCredentials == "custom")
                            replacement = Properties.OptionsCredentialsPage.Default.DefaultUsername;
                    break;
                case "password":
                    //replacement = _connectionInfo.Password.ConvertToUnsecureString();
                    replacement = _connectionInfo.Password;
                    if (string.IsNullOrEmpty(replacement) && Properties.OptionsCredentialsPage.Default.EmptyCredentials == "custom")
                        replacement = OptionPasswords.Unprotect(Properties.OptionsCredentialsPage.Default.DefaultPassword);
                    break;
                case "domain":
                    replacement = _connectionInfo.Domain;
                    if (string.IsNullOrEmpty(replacement))
                        if (Properties.OptionsCredentialsPage.Default.EmptyCredentials == "windows")
                            replacement = Environment.UserDomainName;
                        else if (Properties.OptionsCredentialsPage.Default.EmptyCredentials == "custom")
                            replacement = Properties.OptionsCredentialsPage.Default.DefaultDomain;
                    break;
                case "description":
                    replacement = _connectionInfo.Description;
                    break;
                case "macaddress":
                    replacement = _connectionInfo.MacAddress;
                    break;
                case "userfield":
                    replacement = _connectionInfo.UserField;
                    break;
                default:
                    // A variable of Windows keeps its value: a list of someone else must not decide what %ProgramFiles% is.
                    return Environment.GetEnvironmentVariable(variable) == null && UserFields.TryGet(_connectionInfo.UserFields, variable, out string value)
                        ? value
                        : original;
            }

            return replacement;
        }

        private string PerformReplacements(string input, List<Replacement> replacements)
        {
            int index;
            string result = input;

            for (index = result.Length; index >= 0; index--)
            {
                foreach (Replacement replacement in replacements)
                {
                    if (replacement.Start != index)
                    {
                        continue;
                    }

                    string before = result.Substring(0, replacement.Start);
                    string after = result.Substring(replacement.Start + replacement.Length);
                    result = before + replacement.Value + after;
                }
            }

            return result;
        }

        private enum EscapeType
        {
            All,
            ShellMetacharacters,
            None
        }

        private struct Replacement(int start, int length, string value)
        {
            public int Start { get; } = start;

            public int Length { get; } = length;

            public string Value { get; } = value;
        }
    }
}