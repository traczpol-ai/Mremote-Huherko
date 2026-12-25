using System;
using System.Runtime.Versioning;
using System.Windows.Forms;
using ExternalConnectors;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.App
{
    /// <summary>What the connectors for password vaults ask and tell the user, in the language of the user.</summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectorQuestions
    {
        /// <summary>Shows the question and returns true when the user agrees. Replaced by tests.</summary>
        internal static Func<string, bool> AskUser { get; set; } = question =>
            MessageBox.Show(question, Application.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        internal static void Register()
        {
            ServerAddress.ConfirmUnencrypted = server => AskUser(string.Format(Language.ConnectorUnencryptedQuestion, server, Environment.NewLine));
            ServerAddress.RedirectRefusedText = (from, to) => string.Format(Language.ConnectorRedirectRefused, from, to);
        }
    }
}
