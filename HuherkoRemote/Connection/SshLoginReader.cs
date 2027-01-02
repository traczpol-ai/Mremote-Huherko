using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using ExternalConnectors;
using HuherkoRemote.App;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Messages;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.Cmdline;

namespace HuherkoRemote.Connection
{
    /// <summary>Finds what an SSH session would log in with, for plugins that connect to the same server by themselves.</summary>
    [SupportedOSPlatform("windows")]
    internal static class SshLoginReader
    {
        /// <param name="info">The connection with the login that the user has for it.</param>
        /// <returns>Null if the user refuses to send a secret of a vault to this server.</returns>
        internal static async Task<PluginSshLogin?> ReadAsync(ConnectionInfo info)
        {
            bool isSsh = info.Protocol is ProtocolType.SSH1 or ProtocolType.SSH2;
            PuttyKeySettings settings = isSsh ? PuttyKeySettings.Read(info.PuttySession) : PuttyKeySettings.None;
            (string? keyFile, bool noAgent) = isSsh ? ReadOptions(info.SSHOptions) : (null, false);
            keyFile ??= settings.KeyFile;
            bool useAgent = settings.UseAgent && !noAgent;

            if (!isSsh || info is PuttySessionInfo || !IsVaultWithKeys(info.ExternalCredentialProvider) || string.IsNullOrWhiteSpace(info.UserViaAPI))
                return new PluginSshLogin { Username = info.Username, Password = info.Password, KeyFile = keyFile, UseAgent = useAgent };

            // The plugin goes to this address itself, and not through the SSH tunnel of the connection.
            if (!VaultSecretConsent.Allow(info, ConnectionInfo.Force.None, _ => null, () => []))
                return null;

            string username = "", password = "", domain = "";
            VaultPrivateKey? key = null;
            try
            {
                switch (info.ExternalCredentialProvider)
                {
                    case ExternalCredentialProvider.OnePassword:
                        ExternalConnectors.OP.OnePasswordRead read = await ExternalConnectors.OP.OnePasswordCli.ReadPasswordAsync(info.UserViaAPI);
                        ExternalConnectors.OP.OnePasswordCli.ReadPassword(read, info.UserViaAPI, ref username, ref password, ref domain, ref key);
                        break;
                    case ExternalCredentialProvider.DelineaSecretServer:
                        ExternalConnectors.DSS.SecretServerInterface.FetchSecretFromServer(info.UserViaAPI, out username, out password, out _, out key);
                        break;
                    default:
                        ExternalConnectors.CPS.PasswordstateInterface.FetchSecretFromServer(info.UserViaAPI, out username, out password, out _, out key);
                        break;
                }
            }
            catch (Exception ex)
            {
                // The values that a failed call leaves behind are not a login.
                username = password = "";
                key = null;
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.VaultLoginReadFailed + Environment.NewLine + ex.GetBaseException().Message);
            }

            return new PluginSshLogin
            {
                IsFromVault = true,
                Username = string.IsNullOrEmpty(username) ? info.Username : username,
                Password = password ?? "",
                PrivateKey = VaultKeyFile.ToPuttyFile(key),
                KeyFile = keyFile,
                UseAgent = useAgent
            };
        }

        private static bool IsVaultWithKeys(ExternalCredentialProvider provider) =>
            provider is ExternalCredentialProvider.OnePassword or ExternalCredentialProvider.DelineaSecretServer or ExternalCredentialProvider.ClickstudiosPasswordState;

        /// <summary>
        /// The key file and the use of the agent in the SSH options, which PuTTY prefers to its settings. An option that PuTTY
        /// would only get after a question, such as a key on another computer, does not count here.
        /// </summary>
        internal static (string? KeyFile, bool NoAgent) ReadOptions(string? sshOptions)
        {
            if (string.IsNullOrWhiteSpace(sshOptions)) return (null, false);

            CommandLineArguments arguments = new() { EscapeForShell = false };
            PuttyBase.AddArgumentString(arguments, sshOptions);
            string commandLine = arguments.ToString();
            string[] options = string.IsNullOrWhiteSpace(commandLine) ? [] : ExternalToolArgumentParser.SplitAsWindows(commandLine);
            string? keyFile = null;
            for (int i = 0; i + 1 < options.Length; i++)
            {
                if (options[i] == "-i" && !options[i + 1].StartsWith('-') && !PuttyLocalOptions.IsNetworkPath(options[i + 1])) keyFile = options[i + 1];
            }

            return (keyFile, options.Any(option => option is "-noagent" or "-nopagent" or "-nopageant"));
        }
    }
}
