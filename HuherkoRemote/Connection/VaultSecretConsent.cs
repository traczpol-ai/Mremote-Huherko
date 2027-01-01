using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Dialogs;

namespace HuherkoRemote.Connection
{
    /// <summary>
    /// Asks before a secret from a password vault goes to a server for the first time. A connection names both the
    /// secret and the server, and it may have been written by someone else, who could have any secret of the user sent
    /// to a server of their own. The answer counts for the pair, so a changed connection is asked about again.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class VaultSecretConsent
    {
        private const int LongestShownText = 300;

        internal enum Answer
        {
            Refuse,
            Allow,
            AllowAll
        }

        /// <param name="Secret">What the user recognizes the secret by</param>
        /// <param name="Server">The servers on the way and the one that gets the secret</param>
        /// <param name="Key">The hash of all values that decide which secret is read and where it goes</param>
        internal sealed record SecretUse(ExternalCredentialProvider Provider, string Secret, string Server, string Key);

        /// <summary>Shows the text and returns the choice. Replaced by tests.</summary>
        internal static Func<string, Answer> AskUser { get; set; } = ShowQuestion;

        /// <summary>Returns false when the connection must not be started.</summary>
        /// <param name="tunnelOf">Finds the SSH connection that another one is tunneled through, or null.</param>
        /// <param name="list">All connections in the list, for the answer that allows them together.</param>
        internal static bool Allow(ConnectionInfo info, ConnectionInfo.Force force, Func<ConnectionInfo, ConnectionInfo> tunnelOf,
                                   Func<IEnumerable<ConnectionInfo>> list)
        {
            foreach (SecretUse use in FindWithTunnel(info, force, tunnelOf(info)))
            {
                if (Allowed().Contains(use.Key)) continue;

                string text = string.Format(Language.VaultSecretDetails, Printable(info.Name), ProviderName(use.Provider), Environment.NewLine,
                                            Printable(use.Secret), Printable(use.Server));
                switch (AskUser(text))
                {
                    case Answer.Allow:
                        Remember([use]);
                        break;
                    case Answer.AllowAll:
                        Remember(list().SelectMany(other => Find(other, ConnectionInfo.Force.None, tunnelOf(other))).Append(use));
                        break;
                    default:
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.VaultSecretRefused, Printable(use.Server)));
                        return false;
                }
            }

            return true;
        }

        /// <summary>Whether <see cref="Allow"/> would ask something.</summary>
        internal static bool NeedsAnswer(ConnectionInfo info, ConnectionInfo.Force force, ConnectionInfo tunnel)
        {
            HashSet<string> allowed = Allowed();
            return FindWithTunnel(info, force, tunnel).Any(use => !allowed.Contains(use.Key));
        }

        private static IEnumerable<SecretUse> FindWithTunnel(ConnectionInfo info, ConnectionInfo.Force force, ConnectionInfo tunnel) =>
            tunnel == null ? Find(info, force, null) : Find(tunnel, ConnectionInfo.Force.None, null).Concat(Find(info, force, tunnel));

        /// <summary>
        /// The secrets that the connection reads, under the same conditions as <see cref="RdpProtocol"/> and
        /// <see cref="PuttyBase"/>.
        /// </summary>
        internal static List<SecretUse> Find(ConnectionInfo info, ConnectionInfo.Force force, ConnectionInfo tunnel)
        {
            List<SecretUse> found = [];
            bool isRdp = info.Protocol == ProtocolType.RDP;
            bool isSsh = info.Protocol is ProtocolType.SSH1 or ProtocolType.SSH2 && info is not PuttySessionInfo;
            if ((!isRdp && !isSsh) || (isRdp && force.HasFlag(ConnectionInfo.Force.NoCredentials)))
                return found;

            List<string> route = [];
            if (tunnel != null) route.Add(Address(tunnel.Hostname, tunnel.Port));
            bool hasGateway = isRdp && info.RDGatewayUsageMethod != RDGatewayUsageMethod.Never;
            if (hasGateway) route.Add(Address(info.RDGatewayHostname, null));

            if (hasGateway)
                Add(found, info, RdpProtocol.GatewayCredentialProvider(info), info.RDGatewayUserViaAPI, info.RDGatewayUsername, route);
            route.Add(Address(info.Hostname, info.Port));
            // Microsoft Entra gets no password from this program.
            if (!isRdp || !info.UseEntraSso) Add(found, info, info.ExternalCredentialProvider, info.UserViaAPI, info.Username, route);
            return found;
        }

        private static void Add(List<SecretUse> found, ConnectionInfo info, ExternalCredentialProvider provider, string reference,
                                string username, List<string> route)
        {
            string secret = reference ?? "";
            string engine = "";
            if (provider == ExternalCredentialProvider.VaultOpenbao)
            {
                engine = info.VaultOpenbaoSecretEngine.ToString();
                secret = $"{info.VaultOpenbaoMount}/{info.VaultOpenbaoRole}";
                // In a key/value secret, the user name is the name of the value.
                if (info.VaultOpenbaoSecretEngine == VaultOpenbaoSecretEngine.Kv) secret += $" ({username})";
            }

            // Without a reference nothing can be read.
            if (provider == ExternalCredentialProvider.None || string.IsNullOrWhiteSpace(secret)) return;

            string server = string.Join(" > ", route);
            byte[] values = JsonSerializer.SerializeToUtf8Bytes(new[] { provider.ToString(), engine, secret, server });
            found.Add(new SecretUse(provider, secret, server, Convert.ToBase64String(SHA256.HashData(values))));
        }

        private static string Address(string host, int? port) =>
            (host ?? "").Trim().ToLowerInvariant() + (port == null ? "" : ":" + port);

        // Kept in the options of the user: nothing that comes with a connection can add to it.
        private static HashSet<string> Allowed() =>
            (OptionsCredentialsPage.Default.AllowedVaultSecrets ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

        private static void Remember(IEnumerable<SecretUse> uses)
        {
            HashSet<string> allowed = Allowed();
            allowed.UnionWith(uses.Select(use => use.Key));
            OptionsCredentialsPage.Default.AllowedVaultSecrets = string.Join(';', allowed);
            try
            {
                OptionsCredentialsPage.Default.Save();
            }
            catch (Exception ex)
            {
                // The answer still counts until the program is closed.
                Runtime.MessageCollector.AddExceptionMessage("Saving the allowed vault secrets failed", ex);
            }
        }

        private static string ProviderName(ExternalCredentialProvider provider) =>
            new MiscTools.EnumTypeConverter(typeof(ExternalCredentialProvider)).ConvertToString(provider);

        private static string Printable(string text)
        {
            string line = new((text ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            return line.Length > LongestShownText ? line[..LongestShownText] + "..." : line;
        }

        private static Answer ShowQuestion(string text)
        {
            // The safe choice comes first, where the focus starts.
            TaskAnswer answer = new TaskPrompt(Language.VaultSecretQuestion)
            {
                Content = text,
                Commands = [Language.VaultSecretRefuse, Language.VaultSecretAllow, Language.VaultSecretAllowAll],
                Icon = MessageBoxIcon.Warning
            }.Show();
            return answer.Command switch
            {
                1 => Answer.Allow,
                2 => Answer.AllowAll,
                _ => Answer.Refuse
            };
        }
    }
}
