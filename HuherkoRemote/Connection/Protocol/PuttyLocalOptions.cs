using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.Cmdline;

namespace HuherkoRemote.Connection.Protocol
{
    /// <summary>
    /// Guards the PuTTY options that run a program or write a file on this computer. The SSH options and the
    /// host name come from the connections file or database, which may have been written by someone else, so
    /// such options are used only after the user has allowed them.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class PuttyLocalOptions
    {
        private const int LongestShownOption = 1000;

        // -proxycmd, -preconnectcommand and -auth-plugin start a program. The log options write a file at a
        // chosen path, with content that the server controls.
        private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
        {
            "proxycmd", "preconnectcommand", "auth-plugin", "log", "sessionlog", "sshlog", "sshrawlog"
        };

        // Kept only while the program runs: nothing that comes with a connection can add to it.
        private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal);

        /// <summary>Shows the question and returns true when the user allows the options.</summary>
        internal static Func<string, bool> AskUser { get; set; } = ShowQuestion;

        /// <summary>
        /// The guarded options in <paramref name="sshOptions"/>, each followed by its value, as PuTTY would
        /// receive them.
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
                if (!IsGuarded(argv[i])) continue;
                found.Add(i + 1 < argv.Length ? argv[i] + " " + argv[i + 1] : argv[i]);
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

            // Only the option names are logged: a value may hold a password.
            string names = string.Join(", ", found.Select(option => option.Split(' ')[0]).Distinct());
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.PuttyLocalOptionsRefused, names));
            return false;
        }

        private static bool IsGuarded(string argument)
        {
            // PuTTY also accepts '_' for '-' in some option names.
            return argument.Length > 1 && argument[0] == '-' && Names.Contains(argument.TrimStart('-').Replace('_', '-'));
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
