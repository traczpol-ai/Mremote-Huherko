using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.Cmdline;

namespace HuherkoRemote.Connection.Protocol
{
    /// <summary>
    /// Asks before PuTTY gets an option that could act on this computer or its network. The SSH options and the
    /// host name come from the connections file or database, which may have been written by someone else, so
    /// only the options listed here as ordinary are used without asking.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class PuttyLocalOptions
    {
        private const int LongestShownOption = 1000;

        // Everything else is asked about, also an option that this list does not know: a program started,
        // a local file read or written, a tunnel into this network, the agent lent to the server, a host key
        // accepted in advance. PuTTY tells upper and lower case apart (-a and -A), so this list does too.
        private static readonly HashSet<string> OrdinaryFlags = new(StringComparer.Ordinal)
        {
            "-ssh", "-2", "-4", "-6", "-C", "-N", "-T", "-t", "-v", "-x", "-a",
            "-noagent", "-nopagent", "-nopageant", "-noshare", "-no-trivial-auth"
        };

        private static readonly HashSet<string> OrdinaryOptionsWithValue = new(StringComparer.Ordinal)
        {
            "-l", "-P", "-pw", "-load", "-i", "-L"
        };

        // port:host:port. An address before the first port would open the tunnel to other computers.
        private static readonly Regex TunnelFromThisComputer =
            new(@"\A[0-9]+:(?:[^:\[\]]+|\[[^\[\]]+\]):[0-9]+\z", RegexOptions.CultureInvariant);

        // Kept only while the program runs: nothing that comes with a connection can add to it.
        private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal);

        /// <summary>Shows the question and returns true when the user allows the options.</summary>
        internal static Func<string, bool> AskUser { get; set; } = ShowQuestion;

        /// <summary>
        /// The options in <paramref name="sshOptions"/> that need consent, each followed by the argument after
        /// it, as PuTTY would receive them.
        /// </summary>
        internal static List<string> Find(string sshOptions)
        {
            CommandLineArguments arguments = new() { EscapeForShell = false };
            PuttyBase.AddArgumentString(arguments, sshOptions);
            string commandLine = arguments.ToString();
            List<string> found = [];
            if (string.IsNullOrWhiteSpace(commandLine)) return found;

            string[] argv = ExternalToolArgumentParser.SplitAsWindows(commandLine);
            for (int i = 0; i < argv.Length; i++)
            {
                string next = i + 1 < argv.Length ? argv[i + 1] : null;
                if (OrdinaryFlags.Contains(argv[i])) continue;
                if (IsOrdinaryWithValue(argv[i], next))
                {
                    i++;
                    continue;
                }

                found.Add(next == null ? argv[i] : argv[i] + " " + next);
                // Only a plain value is skipped: an option is judged itself, because it is not known here
                // whether PuTTY takes it as the value.
                if (argv[i].StartsWith('-') && next?.StartsWith('-') == false) i++;
            }

            return found;
        }

        /// <summary>Returns false when the connection must not be started.</summary>
        internal static bool Allow(ConnectionInfo info)
        {
            // A saved PuTTY session does not put its host name on the command line.
            if (info is not PuttySessionInfo && info.Hostname?.StartsWith('-') == true)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.PuttyHostnameIsOption);
                return false;
            }

            List<string> found = Find(info.SSHOptions);
            if (found.Count == 0) return true;

            string key = string.Join("\n", found);
            if (Allowed.Contains(key)) return true;

            string question = string.Format(Language.PuttyLocalOptionsQuestion, Printable(info.Name),
                                            Environment.NewLine, string.Join(Environment.NewLine, found.Select(Printable)));
            if (AskUser(question))
            {
                Allowed.Add(key);
                return true;
            }

            // Only the option names are logged: a value, or a stray word after -pw, may hold a password.
            string names = string.Join(", ", found
                .Where((option, index) => option.StartsWith('-') && (index == 0 || !found[index - 1].StartsWith("-pw ")))
                .Select(option => option.Split(' ')[0]).Distinct());
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.PuttyLocalOptionsRefused, names));
            return false;
        }

        private static bool IsOrdinaryWithValue(string option, string value)
        {
            if (value == null || value.StartsWith('-') || !OrdinaryOptionsWithValue.Contains(option)) return false;

            return option switch
            {
                // Windows would sign in to the other computer to open the key.
                "-i" => !IsNetworkPath(value),
                "-L" => TunnelFromThisComputer.IsMatch(value),
                _ => true
            };
        }

        internal static bool IsNetworkPath(string path)
        {
            return path.Length > 1 && (path[0] is '\\' or '/') && (path[1] is '\\' or '/');
        }

        private static string Printable(string text)
        {
            string line = new((text ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            return line.Length > LongestShownOption ? line[..LongestShownOption] + "..." : line;
        }

        private static bool ShowQuestion(string question)
        {
            return MessageBox.Show(question, Application.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                                   MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }
}
