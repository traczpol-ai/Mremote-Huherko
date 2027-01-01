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
        private static readonly PendingPaths Pending = new(
            () => OptionsBackupPage.Default.PendingFormatCopyNotice, paths => OptionsBackupPage.Default.PendingFormatCopyNotice = paths);

        internal static void Add(string copyPath) => Pending.Add(copyPath);

        /// <summary>For a copy that the user has been told about in another way.</summary>
        internal static void Remove(string copyPath) => Pending.Remove(copyPath);

        /// <summary>
        /// The text to show about the copies not reported yet, or null when there are none.
        /// Each copy is reported once.
        /// </summary>
        internal static string Take() => Pending.Take() is { } copies ? string.Format(Language.ConnectionsFileFormatCopyKept, copies) : null;
    }

    /// <summary>
    /// The copies of the user's own version that were made at exit, because another program had changed the connections file and
    /// nobody could be asked any more.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class OwnVersionNotice
    {
        private static readonly PendingPaths Pending = new(
            () => OptionsBackupPage.Default.PendingOwnVersionNotice, paths => OptionsBackupPage.Default.PendingOwnVersionNotice = paths);

        internal static void Add(string copyPath) => Pending.Add(copyPath);

        internal static string Take() => Pending.Take() is { } copies ? string.Format(Language.ConnectionsFileConflictOwnKept, copies) : null;
    }
}
