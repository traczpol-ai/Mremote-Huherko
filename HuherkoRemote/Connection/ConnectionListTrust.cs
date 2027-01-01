using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Dialogs;

namespace HuherkoRemote.Connection
{
    /// <summary>
    /// What happens with a connection list whose file was changed without the master password. It can be opened, but then every
    /// connection asks before it uses what the file says: another server would otherwise get the saved password.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectionListTrust
    {
        private const int LongestShownText = 300;

        internal enum Answer
        {
            Refuse,
            Once,
            TrustList
        }

        // Of connections in a list that is not trusted, until the program ends
        private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal);

        /// <summary>Asks whether the user trusts the whole file. Replaced by tests.</summary>
        internal static Func<string, bool> AskForList { get; set; } = ShowListQuestion;

        /// <summary>Asks whether to import a changed file. Replaced by tests.</summary>
        internal static Func<string, bool> AskForImport { get; set; } = ShowImportQuestion;

        /// <summary>Shows what a connection uses and asks for it. Replaced by tests.</summary>
        internal static Func<string, Answer> AskForConnection { get; set; } = ShowConnectionQuestion;

        /// <summary>After a list was read: asks if its file was changed.</summary>
        /// <param name="name">What the user calls the file.</param>
        /// <param name="path">Null if the list is not in a file.</param>
        /// <returns>Whether the user trusts a changed file, which should then be saved as it is.</returns>
        internal static bool Confirm(RootNodeInfo root, string name, string path)
        {
            // An earlier copy of the file, from before it had a mark, must not be taken for a file that never had one.
            if (root.Content == ConnectionListContent.NotMarked && path != null && IsRemembered(path))
                root.Content = ConnectionListContent.Changed;
            if (root.Content != ConnectionListContent.Changed) return false;

            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.ConnectionsFileChanged, name));
            if (!AskForList(name)) return false;
            root.Content = ConnectionListContent.NotMarked;
            return true;
        }

        /// <summary>Connections that are imported lose what is known about their file, so this is the last time to ask.</summary>
        internal static bool AllowImport(RootNodeInfo root, string name) => root.Content != ConnectionListContent.Changed || AskForImport(name);

        /// <summary>Whether the connection may be used: always, unless its list is not trusted and the user refuses.</summary>
        internal static bool Allow(ConnectionInfo connection)
        {
            if (RootOf(connection) is not { Content: ConnectionListContent.Changed } root) return true;

            ConnectionInfo tunnel = ConnectionInitiator.FindSshTunnel(connection);
            string[] uses = Uses(connection, tunnel);
            string key = Convert.ToBase64String(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(uses)));
            lock (Allowed)
                if (Allowed.Contains(key)) return true;

            switch (AskForConnection(Describe(connection, tunnel)))
            {
                case Answer.TrustList:
                    root.Content = ConnectionListContent.NotMarked;
                    // With a new mark, or the next start would ask again.
                    if (Runtime.ConnectionsService.ConnectionTreeModel?.RootNodes.Contains(root) == true)
                        Runtime.ConnectionsService.SaveConnectionsAsync();
                    return true;
                case Answer.Once:
                    lock (Allowed) Allowed.Add(key);
                    return true;
                default:
                    Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.ConnectionFromChangedFileRefused, connection.Name));
                    return false;
            }
        }

        /// <summary>After a file was saved with a mark.</summary>
        internal static void Remember(string path)
        {
            string id = IdOf(path);
            string[] known = Remembered();
            if (known.Contains(id)) return;
            OptionsSecurityPage.Default.MarkedConnectionFiles = string.Join(';', known.Append(id));
            OptionsSecurityPage.Default.Save();
        }

        internal static bool IsRemembered(string path) => Remembered().Contains(IdOf(path));

        internal static void ForgetAnswers()
        {
            lock (Allowed) Allowed.Clear();
        }

        private static string[] Remembered() =>
            (OptionsSecurityPage.Default.MarkedConnectionFiles ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);

        private static string IdOf(string path) =>
            Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToLowerInvariant())), 0, 16);

        private static RootNodeInfo RootOf(ConnectionInfo connection)
        {
            ConnectionInfo node = connection;
            while (node is { Parent: not null }) node = node.Parent;
            return node as RootNodeInfo;
        }

        // Everything in the connection that decides where a login goes and what is started. A change of it needs another answer.
        private static string[] Uses(ConnectionInfo connection, ConnectionInfo tunnel) =>
        [
            connection.ConstantID, connection.Protocol.ToString(), connection.Hostname, connection.Port.ToString(), connection.Username,
            connection.RDGatewayUsageMethod.ToString(), connection.RDGatewayHostname, connection.VNCProxyIP, connection.PreExtApp, connection.PostExtApp,
            connection.ExtApp, connection.SSHOptions, connection.PuttySession, connection.OpeningCommand, connection.RDPStartProgram,
            connection.ExternalCredentialProvider.ToString(), connection.UserViaAPI, tunnel?.Hostname, tunnel?.Port.ToString(), tunnel?.SSHOptions
        ];

        private static string Describe(ConnectionInfo connection, ConnectionInfo tunnel)
        {
            List<string> lines =
            [
                string.Format(Language.ConnectionFromChangedFile, Printable(connection.Name)), "",
                $"{Language.Hostname}: {Printable(connection.Hostname)}:{connection.Port}"
            ];
            Add(Language.SshTunnel, tunnel?.Hostname);
            if (connection.Protocol == Protocol.ProtocolType.RDP && connection.RDGatewayUsageMethod != Protocol.RDP.RDGatewayUsageMethod.Never)
                Add(Language.RdpGatewayHostname, connection.RDGatewayHostname);
            Add(Language.Username, connection.Username);
            Add(Language.ExternalToolBefore, connection.PreExtApp);
            Add(Language.ExternalToolAfter, connection.PostExtApp);
            Add(Language.SshOptions, connection.SSHOptions);
            Add(Language.OpeningCommand, connection.OpeningCommand);
            return string.Join(Environment.NewLine, lines);

            void Add(string name, string value)
            {
                if (!string.IsNullOrWhiteSpace(value)) lines.Add($"{name}: {Printable(value)}");
            }
        }

        private static string Printable(string text)
        {
            string line = new((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            return line.Length > LongestShownText ? line[..LongestShownText] + "..." : line;
        }

        private static bool ShowListQuestion(string name)
        {
            ProgramRoot.CloseSplash();
            // The safe choice comes first, where the focus starts, and is the one without an answer.
            TaskAnswer answer = new TaskPrompt(string.Format(Language.ConnectionsFileChanged, name))
            {
                Content = Language.ConnectionsFileChangedContent,
                Commands = [Language.ConnectionsFileAskEachTime, Language.ConnectionsFileTrust],
                Icon = MessageBoxIcon.Warning
            }.Show();
            return answer.Command == 1;
        }

        private static bool ShowImportQuestion(string name) => new TaskPrompt(string.Format(Language.ConnectionsFileChanged, name))
        {
            Content = Language.ConnectionsFileChangedImport,
            Commands = [Language._Cancel, Language.ConnectionsFileImport],
            Icon = MessageBoxIcon.Warning
        }.Show().Command == 1;

        private static Answer ShowConnectionQuestion(string text)
        {
            TaskAnswer answer = new TaskPrompt(Language.ConnectionFromChangedFileQuestion)
            {
                Content = text,
                Commands = [Language.VaultSecretRefuse, Language.ConnectionFromChangedFileConnect, Language.ConnectionsFileTrust],
                Icon = MessageBoxIcon.Warning
            }.Show();
            return answer.Command switch
            {
                1 => Answer.Once,
                2 => Answer.TrustList,
                _ => Answer.Refuse
            };
        }
    }
}
