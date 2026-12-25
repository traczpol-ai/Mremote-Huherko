using System;
using System.Collections.Generic;
using System.Linq;
using HuherkoRemote.App;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>The messages that type a command and Enter in the window of a PuTTY session.</summary>
    internal static class MultiSshCommand
    {
        private const int EnterKey = 13;

        /// <summary>
        /// Types the command and presses Enter. All messages are there before the first one is posted, so
        /// text that cannot be sent never leaves a part of a command behind. After a message that is not
        /// accepted nothing more is posted, Enter included, so that part of a command is not run.
        /// </summary>
        /// <param name="text">The command.</param>
        /// <param name="post">Posts a message with its wParam to the window, and tells whether it was accepted.</param>
        /// <returns>True when the whole command and Enter were accepted.</returns>
        internal static bool Send(string text, Func<int, int, bool> post)
        {
            List<(int Message, int WParam)> messages = ToMessages(text);
            return messages.All(message => post(message.Message, message.WParam));
        }

        // The window of PuTTY is a Unicode window: WM_CHAR takes UTF-16, a surrogate pair as two messages.
        private static List<(int Message, int WParam)> ToMessages(string text)
        {
            List<(int Message, int WParam)> messages = text.Select(character => (NativeMethods.WM_CHAR, (int)character)).ToList();
            messages.Add((NativeMethods.WM_KEYDOWN, EnterKey));
            return messages;
        }
    }
}
