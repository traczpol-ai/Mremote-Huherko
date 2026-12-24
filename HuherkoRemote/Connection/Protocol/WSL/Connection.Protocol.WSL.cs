using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Connection.Protocol.WSL
{
    [SupportedOSPlatform("windows")]
    public class ProtocolWSL(ConnectionInfo connectionInfo) : ConsoleProtocolBase
    {
        #region Private Fields

        private readonly ConnectionInfo _connectionInfo = connectionInfo;

        #endregion

        #region Protected Properties

        protected override Color BackgroundColor => ColorTranslator.FromHtml("#300A24"); // Ubuntu terminal color

        // wsl.exe starts a second wsl.exe, which holds the session.
        protected override bool StopsChildProcesses => true;

        #endregion

        #region Public Methods

        public override bool Connect()
        {
            try
            {
                // Check if WSL is installed
                if (!IsWslInstalled())
                {
                    Runtime.MessageCollector?.AddMessage(MessageClass.ErrorMsg, 
                        "WSL is not installed on this system. Please install WSL to use this protocol.", true);
                    return false;
                }

                // Build arguments based on connection info
                if (!TryBuildWslArguments(_connectionInfo.Hostname, _connectionInfo.Username,
                                          out string arguments, out string error))
                {
                    Runtime.MessageCollector?.AddMessage(MessageClass.ErrorMsg, error);
                    return false;
                }

                Runtime.MessageCollector?.AddMessage(MessageClass.InformationMsg, 
                    "Attempting to start WSL session.", true);

                // Path to wsl.exe
                string wslExe = @"C:\Windows\System32\wsl.exe";

                StartConsoleProcess(wslExe, arguments);
                ConsoleView.UseUnixLineEndings();

                base.Connect();
                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionMessage(Language.ConnectionFailed, ex);
                return false;
            }
        }

        private bool IsWslInstalled()
        {
            try
            {
                // Check if wsl.exe exists
                string wslPath = @"C:\Windows\System32\wsl.exe";
                if (!File.Exists(wslPath))
                {
                    return false;
                }

                // Additional check: Try to execute wsl.exe --status to verify it's properly installed
                // For now, just check if the file exists
                return true;
            }
            catch
            {
                return false;
            }
        }

        #endregion

        #region Internal Methods

        /// <summary>
        /// Builds the wsl.exe command line from the distribution name (the Hostname field) and the user name.
        /// wsl.exe splits its command line at spaces and tabs and reads the quotes around -d and -u values as
        /// part of the value, so a value cannot be quoted. A value with whitespace would add options or a
        /// command of its own (for example "root -e id"), so it is rejected.
        /// </summary>
        internal static bool TryBuildWslArguments(string rawHostname, string rawUsername,
                                                  out string arguments, out string error)
        {
            arguments = string.Empty;
            error = string.Empty;

            string hostname = (rawHostname ?? string.Empty).Trim();
            string username = (rawUsername ?? string.Empty).Trim();

            // "localhost" is not a distribution name: it selects the default distribution.
            if (hostname.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                hostname = string.Empty;

            // The messages do not repeat the value: it may hold line breaks which would end up in the log.
            if (hostname.Any(IsNotAllowedInWslArgument))
            {
                error = "Cannot start the WSL session: the hostname (distribution name) must not contain " +
                        "spaces, tabs or control characters.";
                return false;
            }

            if (username.Any(IsNotAllowedInWslArgument))
            {
                error = "Cannot start the WSL session: the username must not contain spaces, tabs or control characters.";
                return false;
            }

            if (hostname.Length > 0)
                arguments = $"-d {hostname}";

            if (username.Length > 0)
                arguments = $"{arguments} -u {username}".TrimStart();

            return true;
        }

        private static bool IsNotAllowedInWslArgument(char c) => char.IsWhiteSpace(c) || char.IsControl(c);

        #endregion

        #region Enumerations

        public enum Defaults
        {
            Port = 0 // WSL doesn't use a traditional port
        }

        #endregion
    }
}
