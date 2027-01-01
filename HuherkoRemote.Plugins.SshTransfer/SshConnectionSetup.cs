using System;
using System.IO;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>What the windows of this plugin need before they can connect.</summary>
internal static class SshConnectionSetup
{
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
