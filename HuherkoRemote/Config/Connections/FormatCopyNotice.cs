using System;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>
    /// The copies made by <see cref="ConnectionsFileFormatCopy"/> that the user has not been told about
    /// yet. They keep the earlier encryption and password for good, so a line in the log is not enough.
    /// Stored in the settings: a copy made by the save at exit is reported at the next start.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class FormatCopyNotice
    {
        // Not allowed in a Windows path.
        private const char Separator = '|';

        private static readonly object PendingLock = new();

        internal static void Add(string copyPath)
        {
            ArgumentException.ThrowIfNullOrEmpty(copyPath);
            lock (PendingLock)
            {
                string[] pending = Pending();
                if (pending.Contains(copyPath, StringComparer.OrdinalIgnoreCase)) return;
                OptionsBackupPage.Default.PendingFormatCopyNotice = string.Join(Separator, pending.Append(copyPath));
            }
        }

        /// <summary>For a copy that the user has been told about in another way.</summary>
        internal static void Remove(string copyPath)
        {
            lock (PendingLock)
                OptionsBackupPage.Default.PendingFormatCopyNotice = string.Join(Separator, Pending().Where(path => !path.Equals(copyPath, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>
        /// The text to show about the copies not reported yet, or null when there are none.
        /// Each copy is reported once.
        /// </summary>
        internal static string Take()
        {
            lock (PendingLock)
            {
                string[] pending = Pending();
                if (pending.Length == 0) return null;

                OptionsBackupPage.Default.PendingFormatCopyNotice = "";
                return string.Format(Language.ConnectionsFileFormatCopyKept, string.Join(Environment.NewLine, pending));
            }
        }

        private static string[] Pending() =>
            OptionsBackupPage.Default.PendingFormatCopyNotice.Split(Separator, StringSplitOptions.RemoveEmptyEntries);
    }
}
