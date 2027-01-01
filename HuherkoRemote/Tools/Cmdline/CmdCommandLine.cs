using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Tools.Cmdline
{
    /// <summary>
    /// Command lines for cmd.exe, which also reads the arguments of a batch file. Unlike other programs it ends an argument at a
    /// comma, a semicolon and an equals sign too, runs what follows an ampersand, and knows no backslash before a quotation mark.
    /// Values are put into a template that still has a marker in the place of each, so that they cannot change what is quoted.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class CmdCommandLine
    {
        internal enum ValueKind
        {
            /// <summary>Stays one argument.</summary>
            Argument,

            /// <summary>Can hold several arguments, with spaces between them.</summary>
            Arguments,

            /// <summary>A part of the command line, unless it is inside quotation marks.</summary>
            CommandLine
        }

        // Who reads the arguments after cmd.exe. A batch file puts them into its own commands, where cmd.exe reads them once more.
        private enum Reader
        {
            BatchFile,
            Unknown,
            Program
        }

        internal readonly record struct Value(string Text, ValueKind Kind);

        private const string HarmlessCharacters = @"_.:\/@+-#$~[]{}'*?";

        private const string Separators = " \t,;=";
        private const string Operators = "&|<>";

        private static readonly Regex NameOfBatchFile = new(@"\.(cmd|bat)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Marker = new("\uE000([0-9]+)\uE001");
        private static readonly Regex MarkerHere = new("\\G\uE000([0-9]+)\uE001");
        private static readonly Regex CommandSwitch = new("^(?<options>[^\"]*?)/(?<switch>[ckr])(?<command>.*)$",
                                                          RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

        internal static string MarkerOf(int index) => $"\uE000{index}\uE001";

        internal static bool IsBatchFile(string fileName) =>
            Path.GetExtension(WithoutQuotes(fileName)).ToLowerInvariant() is ".cmd" or ".bat";

        internal static bool IsCmd(string fileName) =>
            Path.GetFileName(WithoutQuotes(fileName)).ToLowerInvariant() is "cmd" or "cmd.exe";

        // Windows ignores dots and spaces at the end of a file name.
        private static string WithoutQuotes(string fileName) => fileName.Trim('"', ' ').TrimEnd('.', ' ');

        /// <summary>The arguments of a batch file that is started by its own name.</summary>
        internal static string ForBatchFile(string template, IReadOnlyList<Value> values) => PutIn(template, values, Reader.BatchFile);

        /// <summary>
        /// The arguments of cmd.exe itself. The command after /c or /k gets quotation marks around it, which /s makes cmd.exe
        /// remove. Without /s it can also remove the first and the last of the command itself, and with them those of a value.
        /// </summary>
        internal static string ForCmd(string template, IReadOnlyList<Value> values, string workingFolder)
        {
            Match match = CommandSwitch.Match(template);
            if (!match.Success)
            {
                // The switch can come from the user field.
                template = PutInCommandLines(template, values);
                match = CommandSwitch.Match(template);
                if (!match.Success)
                    return template;
            }

            string options = PutInCommandLines(match.Groups["options"].Value, values);
            string command = WithoutOuterQuotes(match.Groups["command"].Value.Trim(), values, workingFolder);
            return $"{options}/s /{match.Groups["switch"].Value} \"{PutIn(command, values, GetReader(command, values, workingFolder))}\"";
        }

        /// <summary>The arguments of cmd.exe that run a batch file, for when the file itself cannot be started.</summary>
        internal static string ForCmdRunningBatchFile(string path, string arguments) => $"/s /c \"\"{Quoted(path, Reader.BatchFile, false)}\" {arguments}\"";

        /// <summary>
        /// The full path of the file that cmd.exe would run for this name, which can lack the extension. Null when there is none, as
        /// for the commands of cmd.exe itself.
        /// </summary>
        internal static string FindFile(string fileName, string workingFolder)
        {
            fileName = WithoutQuotes(fileName);
            if (fileName == "") return null;

            string[] extensions = Split("PATHEXT");
            if (Path.HasExtension(fileName))
                extensions = ["", .. extensions];
            return Split("PATH").Prepend(Environment.CurrentDirectory).Prepend(workingFolder)
                                .Where(folder => !string.IsNullOrWhiteSpace(folder))
                                .Select(folder => Path.GetFullPath(Path.Combine(folder.Trim('"', ' '), fileName)))
                                .SelectMany(path => extensions.Select(extension => path + extension))
                                .FirstOrDefault(File.Exists);

            static string[] Split(string variable) => (Environment.GetEnvironmentVariable(variable) ?? "").Split(';');
        }

        private static Reader GetReader(string command, IReadOnlyList<Value> values, string workingFolder)
        {
            string program = Plain(command.StartsWith('"')
                                       ? command[1..].Split('"')[0]
                                       : new string(command.TakeWhile(character => !char.IsWhiteSpace(character)).ToArray()), values);
            string path = FindFile(program, workingFolder) ?? program;
            if (IsBatchFile(path)) return Reader.BatchFile;

            bool isOneCommand = !command.Concat(values.Where(value => value.Kind == ValueKind.CommandLine).SelectMany(value => value.Text))
                                        .Any(character => character is '&' or '|');
            if (isOneCommand && Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".com") return Reader.Program;

            // Behind "call", or as the second of two commands
            return program.Equals("call", StringComparison.OrdinalIgnoreCase) || NameOfBatchFile.IsMatch(Plain(command, values))
                ? Reader.BatchFile
                : Reader.Unknown;
        }

        private static string PutInCommandLines(string template, IReadOnlyList<Value> values)
        {
            return Marker.Replace(template, match =>
            {
                if (GetValue(match, values) is not { } value) return match.Value;
                // Before the command, cmd.exe takes a slash in the value for a switch, also inside quotation marks.
                return value.Kind == ValueKind.Argument ? throw new ArgumentException(Language.ExternalToolValueBeforeCommand) : value.Text;
            });
        }

        // The user can have put quotation marks around the whole command, which cmd.exe removes, or only around its parts.
        private static string WithoutOuterQuotes(string command, IReadOnlyList<Value> values, string workingFolder)
        {
            if (!command.StartsWith('"')) return command;

            int end = command.IndexOf('"', 1);
            if (end < 0) return command[1..];

            string first = command[1..end];
            bool isAll = end == command.Length - 1;
            bool isWord = first.Length > 0 && (isAll || char.IsWhiteSpace(command[end + 1]));
            // A user field that holds the whole command
            bool isCommandLine = isAll && Marker.Matches(first).Any(marker => GetValue(marker, values)?.Kind == ValueKind.CommandLine);
            if (isWord && !isCommandLine && (!first.Any(char.IsWhiteSpace) || FindFile(Plain(first, values), workingFolder) != null))
                return command;

            int last = command.LastIndexOf('"');
            return command[1..last] + command[(last + 1)..];
        }

        private static string Plain(string template, IReadOnlyList<Value> values) =>
            Marker.Replace(template, match => GetValue(match, values)?.Text ?? match.Value);

        private static Value? GetValue(Match marker, IReadOnlyList<Value> values) =>
            int.TryParse(marker.Groups[1].Value, out int index) && index < values.Count ? values[index] : null;

        private static string PutIn(string template, IReadOnlyList<Value> values, Reader reader) =>
            reader == Reader.BatchFile ? PutInForBatchFile(template, values) : PutInForProgram(template, values, reader);

        /// <summary>
        /// A batch file uses its arguments in its own commands, mostly as "%~1", which takes away only the quotation marks at both
        /// ends. Any others would leave a part of the argument unquoted there. So an argument with a value that needs quotation
        /// marks gets them around the whole of it, and the rest of the template stays as it is.
        /// </summary>
        private static string PutInForBatchFile(string template, IReadOnlyList<Value> values)
        {
            StringBuilder result = new();
            StringBuilder asWritten = new();
            StringBuilder content = new();
            bool isQuoted = false;
            bool isCaretQuote = false;
            bool isEscaped = false;
            bool needsQuotes = false;

            void EndArgument()
            {
                result.Append(needsQuotes ? $"\"{content}\"" : asWritten.ToString());
                asWritten.Clear();
                content.Clear();
                needsQuotes = false;
            }

            void AddLiteral(string text)
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char character = text[i];
                    bool wasEscaped = isEscaped;
                    isEscaped = !wasEscaped && character == '^' && (!isQuoted || isCaretQuote);
                    if (!isEscaped)
                    {
                        if (character == '"' && !wasEscaped && isQuoted && !isCaretQuote && i + 1 < text.Length && text[i + 1] == '"')
                        {
                            // Stands for one quotation mark in the argument
                            asWritten.Append(character);
                            content.Append("\"\"");
                            i++;
                        }
                        else if (character == '"')
                        {
                            // The batch file gets a quotation mark with a caret without it, and then it quotes as any other.
                            needsQuotes |= wasEscaped;
                            isQuoted = !isQuoted;
                            isCaretQuote = isQuoted && wasEscaped;
                        }
                        else if (!isQuoted && (Separators.Contains(character) || (!wasEscaped && Operators.Contains(character))))
                        {
                            if (wasEscaped)
                                asWritten.Length--;
                            EndArgument();
                            result.Append(wasEscaped ? "^" : "").Append(character);
                            continue;
                        }
                        else
                        {
                            content.Append(character);
                        }
                    }

                    asWritten.Append(character);
                }
            }

            void AddValue(string text)
            {
                asWritten.Append(text);
                content.Append(Quoted(text, Reader.BatchFile, false));
                needsQuotes |= !IsHarmless(text);
            }

            int position = 0;
            foreach (Match match in Marker.Matches(template))
            {
                if (GetValue(match, values) is not { } value) continue;

                AddLiteral(template[position..match.Index]);
                position = match.Index + match.Length;
                if (value.Kind == ValueKind.CommandLine && !isQuoted)
                {
                    AddLiteral(value.Text);
                    continue;
                }

                // A caret in front belongs to the first character of the value, which needs none.
                if (isEscaped)
                    asWritten.Length--;
                isEscaped = false;
                if (value.Kind == ValueKind.Arguments && !isQuoted)
                {
                    string[] arguments = SplitArguments(value.Text);
                    for (int i = 0; i < arguments.Length; i++)
                    {
                        if (i > 0)
                        {
                            EndArgument();
                            result.Append(' ');
                        }

                        AddValue(arguments[i]);
                    }
                }
                else
                {
                    AddValue(value.Text);
                }
            }

            AddLiteral(template[position..]);
            EndArgument();
            return result.ToString();
        }

        // Follows the template as cmd.exe does, to know for each value whether it is inside quotation marks.
        private static string PutInForProgram(string template, IReadOnlyList<Value> values, Reader reader)
        {
            StringBuilder result = new();
            bool isQuoted = false;
            bool isEscaped = false;

            void Append(string text)
            {
                foreach (char character in text)
                {
                    if (isEscaped)
                        isEscaped = false;
                    else if (character == '"')
                        isQuoted = !isQuoted;
                    else if (character == '^')
                        isEscaped = !isQuoted;
                }

                result.Append(text);
            }

            for (int i = 0; i < template.Length; i++)
            {
                Match match = MarkerHere.Match(template, i);
                if (!match.Success || GetValue(match, values) is not { } value)
                {
                    Append(template[i].ToString());
                    continue;
                }

                i += match.Length - 1;
                if (isQuoted)
                {
                    bool isLast = i + 1 < template.Length && template[i + 1] == '"';
                    result.Append(Quoted(value.Text, reader, isLast));
                    continue;
                }

                string text = value.Kind switch
                {
                    ValueKind.Argument => value.Text == "" ? "" : AsArgument(value.Text, reader),
                    ValueKind.Arguments => string.Join(' ', SplitArguments(value.Text).Select(argument => argument == "" ? "" : AsArgument(argument, reader))),
                    _ => value.Text
                };
                if (isEscaped && text.StartsWith('"'))
                {
                    // A caret in front would take the quotation mark of the value away.
                    result.Length--;
                    isEscaped = false;
                }

                Append(text);
            }

            return result.ToString();
        }

        private static bool IsHarmless(string value) =>
            value.All(character => char.IsLetterOrDigit(character) || HarmlessCharacters.Contains(character));

        private static string AsArgument(string value, Reader reader) => IsHarmless(value) ? value : $"\"{Quoted(value, reader, true)}\"";

        // At the spaces outside quotation marks, which are taken away. An empty argument is two spaces in a row.
        private static string[] SplitArguments(string value)
        {
            List<string> arguments = [];
            StringBuilder argument = new();
            bool isQuoted = false;
            foreach (char character in value)
            {
                if (character == '"')
                {
                    isQuoted = !isQuoted;
                }
                else if (character is ' ' or '\t' && !isQuoted)
                {
                    arguments.Add(argument.ToString());
                    argument.Clear();
                }
                else
                {
                    argument.Append(character);
                }
            }

            arguments.Add(argument.ToString());
            return arguments.ToArray();
        }

        /// <summary>
        /// The value for a place inside quotation marks, where only a quotation mark and a percent sign mean something.
        /// Programs also need the backslashes before a quotation mark twice, those at the end when a quotation mark follows the value.
        /// </summary>
        private static string Quoted(string value, Reader reader, bool isBeforeQuote)
        {
            if (value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                throw new ArgumentException(Language.ExternalToolLineBreakInValue);

            StringBuilder result = new(value.Length);
            int backslashes = 0;
            foreach (char character in value)
            {
                switch (character)
                {
                    case '"':
                        if (reader != Reader.BatchFile)
                            result.Append('\\', backslashes);
                        // Two are safe everywhere, but for some programs the argument then ends. Those get one with a backslash
                        // outside the quotation marks. In a batch file the text after it would not be quoted any more.
                        result.Append(reader == Reader.Program ? "\"\\^\"\"" : "\"\"");
                        break;
                    case '%':
                        // cmd.exe replaces %cd:~,% by nothing, and then a single percent sign is left.
                        result.Append("%%cd:~,%");
                        break;
                    default:
                        result.Append(character);
                        break;
                }

                backslashes = character == '\\' ? backslashes + 1 : 0;
            }

            if (isBeforeQuote && reader != Reader.BatchFile)
                result.Append('\\', backslashes);
            return result.ToString();
        }
    }
}
