// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Dialogs;

namespace HuherkoRemote.Connection.Protocol.WinBox
{
    /// <summary>What happens with the password of a connection. The numbers are in the settings.</summary>
    public enum WinBoxPasswordUse
    {
        Ask = 0,
        CommandLine = 1,
        TypeInWinBox = 2
    }

    /// <summary>
    /// Starts WinBox of MikroTik. The program is only ever the one that the user chose in the options: a connections file cannot name
    /// another one. It gets its arguments as a list, so nothing in a connection can become another argument.
    /// <para>
    /// WinBox takes a password only from its command line, which every program of the same Windows account can read while WinBox
    /// runs. There is no option to read it from standard input, a file or the environment. So the user decides about it first.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class WinBoxProgram
    {
        internal const int DefaultPort = 8291;

        private static readonly Regex MacAddress = new(@"\A[0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5}\z", RegexOptions.CultureInvariant);

        /// <summary>Asks whether the password may be on the command line. Replaced by tests.</summary>
        internal static Func<(WinBoxPasswordUse Use, bool IsAlways)> AskAboutPassword { get; set; } = ShowPasswordQuestion;

        /// <returns>The program chosen in the options, or null if there is none that can be started.</returns>
        internal static string FindProgram()
        {
            string path = OptionsAdvancedPage.Default.WinBoxPath?.Trim();
            return !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path) && PathValidator.IsValidExecutablePath(path)
                   && Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
                ? path
                : null;
        }

        /// <returns>The address as WinBox expects it, or null if it is none.</returns>
        internal static string Address(string host, int port)
        {
            host = (host ?? "").Trim();
            // WinBox connects to a neighbor by its MAC address, which has no port.
            if (MacAddress.IsMatch(host)) return host;

            // Nothing else is an address, and a value like --romon would be an option.
            if (host.StartsWith('-') || host.Contains('/')) return null;
            switch (Uri.CheckHostName(host))
            {
                case UriHostNameType.Unknown:
                    return null;
                case UriHostNameType.IPv6:
                    host = $"[{host.Trim('[', ']')}]";
                    break;
            }

            return port is > 0 and <= 65535 and not DefaultPort ? host + ":" + port.ToString(CultureInfo.InvariantCulture) : host;
        }

        /// <summary>
        /// The user name only goes with a password: WinBox logs in at once if it has both, and otherwise waits with the address filled in.
        /// </summary>
        /// <param name="address">A valid <see cref="Address"/>.</param>
        internal static IReadOnlyList<string> Arguments(string address, string username, string password) =>
            HasLogin(username, password) ? [address, username, password] : [address];

        /// <summary>Whether WinBox can get the login. It would take a value with a hyphen at the beginning for an option.</summary>
        internal static bool HasLogin(string username, string password) =>
            !string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password) && !username.StartsWith('-') && !password.StartsWith('-');

        /// <summary>Whether the password may be on the command line. Asks the user if they have not decided for good.</summary>
        internal static bool AllowPassword()
        {
            WinBoxPasswordUse use = (WinBoxPasswordUse)OptionsAdvancedPage.Default.WinBoxPasswordUse;
            if (use is WinBoxPasswordUse.CommandLine or WinBoxPasswordUse.TypeInWinBox) return use == WinBoxPasswordUse.CommandLine;

            (use, bool isAlways) = AskAboutPassword();
            if (isAlways) OptionsAdvancedPage.Default.WinBoxPasswordUse = (int)use;
            return use == WinBoxPasswordUse.CommandLine;
        }

        private static (WinBoxPasswordUse, bool) ShowPasswordQuestion()
        {
            TaskAnswer answer = new TaskPrompt(Language.WinBoxPasswordQuestion)
            {
                Content = Language.WinBoxPasswordQuestionContent,
                // The safe choice comes first, where the focus starts.
                Commands = [Language.WinBoxPasswordType, Language.WinBoxPasswordCommandLine],
                CheckBox = Language.CheckboxDoNotShowThisMessageAgain,
                Icon = MessageBoxIcon.Warning
            }.Show();
            return answer.Command switch
            {
                0 => (WinBoxPasswordUse.TypeInWinBox, answer.IsChecked),
                1 => (WinBoxPasswordUse.CommandLine, answer.IsChecked),
                _ => (WinBoxPasswordUse.Ask, false)
            };
        }
    }
}
