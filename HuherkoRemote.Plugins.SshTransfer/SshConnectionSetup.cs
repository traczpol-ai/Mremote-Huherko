using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>What the windows of this plugin need before they can connect.</summary>
internal static class SshConnectionSetup
{
    private static readonly IReadOnlyList<ISshAgent> Agents = [new SshAgentClient(new PageantWindow()), new SshAgentClient(new OpenSshAgentPipe())];

    /// <summary>The login that the SSH session of the connection uses. Call it on the UI thread.</summary>
    /// <returns>Null if the user does not want to send a secret of a vault to this server.</returns>
    public static async Task<PluginSshLogin?> ReadLoginAsync(IPluginConnection connection) => connection is ISshLoginProvider provider
        ? await provider.ReadSshLoginAsync()
        : new PluginSshLogin { Username = connection.Username, Password = connection.Password };

    /// <param name="owner">The control to which a question about a passphrase belongs.</param>
    public static LoginPreparer CreateLoginPreparer(IPluginContext context, Control owner)
    {
        LoginTexts texts = new(context.Resources.GetString);
        return new LoginPreparer(new WinFormsPassphrasePrompt(owner, texts), Agents, texts, message => context.Messages.Warning(message));
    }

    /// <summary>The user name of the connection, with its domain if it has one.</summary>
    public static string UserName(IPluginConnection connection)
    {
        if (string.IsNullOrWhiteSpace(connection.Domain))
        {
            return connection.Username;
        }

        if (string.IsNullOrWhiteSpace(connection.Username))
        {
            return connection.Domain;
        }

        return $@"{connection.Domain}\{connection.Username}";
    }

    /// <param name="owner">The control to which a question about a host key belongs.</param>
    /// <exception cref="InvalidOperationException">It is not known where the trusted keys are saved.</exception>
    public static HostKeyConnector CreateHostKeyConnector(IPluginContext context, Control owner)
    {
        if (context is not IPluginStorageContext storage ||
            storage.SettingsDirectory is not { Length: > 0 } directory ||
            !Path.IsPathFullyQualified(directory))
        {
            throw new InvalidOperationException(context.Resources.GetString("SshHostKeyStoreLocationUnknown", "The location of the SSH known-hosts file is not available. The transfer was not started."));
        }

        KnownHostsFileStore store = new(Path.Combine(directory, KnownHostsFileStore.DefaultFileName));
        WinFormsHostKeyPrompt prompt = new(owner, context.Resources.GetString);
        return new HostKeyConnector(store, prompt, message => context.Messages.Info(message));
    }
}
