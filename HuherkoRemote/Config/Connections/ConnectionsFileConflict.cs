using System;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Connection;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>What happens with the two versions of a connections file that another program has changed.</summary>
    public enum ConnectionsFileConflictAnswer
    {
        /// <summary>Nothing for now. The file is not written, and the user is asked again at the next change of it or the next time they save.</summary>
        Later,
        KeepCopyAndReload,
        Reload,
        Overwrite
    }

    /// <summary>Keeps one of the two versions of a connections file next to it, or in the folder of the settings if that is not possible.</summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectionsFileConflict
    {
        /// <summary>Saves the open connections as a copy, with their master password.</summary>
        /// <returns>The path of the copy.</returns>
        internal static string KeepOwn(ConnectionTreeModel connections, string filePath) =>
            Keep(filePath, copy => new XmlConnectionsSaver(copy, new SaveFilter(), ConnectionsSaveReason.None).Save(connections));

        /// <summary>Keeps what another program has saved, as it is.</summary>
        /// <returns>The path of the copy.</returns>
        internal static string KeepOther(ConnectionsFileVersion version, string filePath)
        {
            string path = Keep(filePath, copy =>
            {
                using FileStream stream = new(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(version.Content);
                stream.Flush(true);
            });

            // Otherwise a copy without a mark would be opened as a file that never had one.
            if (ConnectionListTrust.IsRemembered(filePath)) ConnectionListTrust.Remember(path);
            return path;
        }

        private static string Keep(string filePath, Action<string> save)
        {
            string name = $"{Path.GetFileNameWithoutExtension(filePath)}.conflict-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
            string extension = Path.GetExtension(filePath);
            string beside = FreePath(Path.GetDirectoryName(Path.GetFullPath(filePath)), name, extension);
            try
            {
                save(beside);
                return beside;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage($"{beside} could not be saved", ex, Messages.MessageClass.WarningMsg);
            }

            Directory.CreateDirectory(SettingsFileInfo.SettingsPath);
            string inSettings = FreePath(SettingsFileInfo.SettingsPath, name, extension);
            save(inSettings);
            return inSettings;
        }

        private static string FreePath(string folder, string name, string extension)
        {
            string path = Path.Combine(folder, name + extension);
            for (int number = 2; File.Exists(path); number++) path = Path.Combine(folder, $"{name}-{number}{extension}");
            return path;
        }

        internal static void Report(string path, bool isOwn) =>
            Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg,
                string.Format(isOwn ? Language.ConnectionsFileConflictOwnKept : Language.ConnectionsFileConflictOtherKept, path));
    }
}
