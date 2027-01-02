// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Messages;

namespace HuherkoRemote.UI.Dialogs
{
    /// <summary>
    /// Reminds of old copies with passwords in the database while the program runs. Never more than one window, and only at a
    /// moment in which the user does nothing else with the program.
    /// </summary>
    /// <param name="isQuiet">Whether a window would disturb nobody now</param>
    /// <param name="isClosing">Whether the program ends</param>
    [SupportedOSPlatform("windows")]
    internal sealed class SqlOldCopiesReminder(Func<bool> isQuiet, Func<bool> isClosing, IWin32Window owner)
    {
        // The start has questions of its own, and sessions that are opened again.
        private static readonly TimeSpan AfterStart = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan Between = TimeSpan.FromHours(4);

        internal TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

        /// <summary>From the thread of the windows. Completes when the program ends.</summary>
        public async Task RunAsync()
        {
            await Task.Delay(AfterStart);
            while (!isClosing())
            {
                await CheckAsync(DateTime.UtcNow);
                await Task.Delay(Between);
            }
        }

        internal async Task CheckAsync(DateTime now)
        {
            try
            {
                if (SqlOldCopiesPrompt.CurrentDatabase is not { } database) return;
                while (await Task.Run(() => SqlOldCopiesPrompt.FindDue(database, now)) is { } copy)
                {
                    if (isQuiet())
                    {
                        if (SqlOldCopiesPrompt.CurrentDatabase == database) SqlOldCopiesPrompt.Remind(database, copy, now, owner);
                        return;
                    }

                    while (!isQuiet())
                    {
                        if (isClosing()) return;
                        await Task.Delay(PollInterval);
                    }

                    // It can have taken hours, so the copy is looked for again.
                    if (SqlOldCopiesPrompt.CurrentDatabase != database) return;
                }
            }
            catch (Exception ex)
            {
                // Nothing that the user has to do anything about: the next attempt follows.
                Runtime.MessageCollector.AddExceptionStackTrace("The old copies in the database could not be checked", ex, MessageClass.WarningMsg);
            }
        }
    }
}
