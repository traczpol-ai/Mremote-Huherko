using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.DataProviders
{
    [SupportedOSPlatform("windows")]
    public class FileBackupCreator
    {
        // The chosen folder that could not be used last time, so that not every save warns about it again.
        private static string _unavailableFolder;

        public void CreateBackupFile(string fileName)
        {
            try
            {
                // First, so a path with traversal sequences is refused whether or not a backup is due.
                PathValidator.ValidatePathOrThrow(fileName, nameof(fileName));

                if (WeDontNeedToBackup(fileName))
                    return;

                if (!CreateInChosenFolder(fileName))
                    CreateIn(BackupFiles.FolderBeside(fileName), fileName);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.ConnectionsFileBackupFailed, ex,
                                                             MessageClass.WarningMsg);
                throw;
            }
        }

        // A drive that is not connected must not stop the connections from being saved.
        private static bool CreateInChosenFolder(string fileName)
        {
            string chosenFolder = BackupFiles.ChosenFolder;
            if (chosenFolder == null)
                return false;

            try
            {
                if (!BackupFiles.IsUsableFolder(chosenFolder))
                    throw new DirectoryNotFoundException(chosenFolder);

                CreateIn(BackupFiles.FolderInside(chosenFolder, fileName), fileName);
                _unavailableFolder = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_unavailableFolder != chosenFolder)
                    Runtime.MessageCollector.AddExceptionMessage(string.Format(Language.BackupFolderUnavailable, chosenFolder), ex,
                                                                 MessageClass.WarningMsg, false);
                _unavailableFolder = chosenFolder;
                return false;
            }
        }

        private static void CreateIn(string folder, string fileName)
        {
            Directory.CreateDirectory(folder);

            if (NewestBackupIsTheSame(folder, fileName))
                return;

            DateTime now = DateTime.Now;
            string backupFileName = Path.Combine(folder, BackupFiles.NameFor(fileName, now));
            if (File.Exists(backupFileName))
                backupFileName = Path.Combine(folder, BackupFiles.NameFor(fileName, now, withTimeSuffix: true));

            // Gets its name when it is complete, so that part of a file never counts as a backup.
            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(fileName, temporary);
                File.Move(temporary, backupFileName);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        // The backup at exit is of the state that the first edit after the next start backs up as well.
        // A copy keeps the time its file was written, so a file saved again counts as a new state.
        private static bool NewestBackupIsTheSame(string folder, string fileName)
        {
            try
            {
                string newest = BackupFiles.Find(fileName, folder).FirstOrDefault();
                return newest != null
                       && File.GetLastWriteTimeUtc(fileName) == File.GetLastWriteTimeUtc(newest)
                       && new FileInfo(fileName).Length == new FileInfo(newest).Length
                       && File.ReadAllBytes(fileName).AsSpan().SequenceEqual(File.ReadAllBytes(newest));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // One backup too many does no harm; a save that fails because an old backup is in use does.
                Runtime.MessageCollector.AddExceptionMessage($"Could not compare the backups in {folder}", ex, MessageClass.DebugMsg);
                return false;
            }
        }

        private bool WeDontNeedToBackup(string filePath)
        {
            return FeatureIsTurnedOff() || FileDoesntExist(filePath);
        }

        private bool FileDoesntExist(string filePath)
        {
            return !File.Exists(filePath);
        }

        private bool FeatureIsTurnedOff()
        {
            return Properties.OptionsBackupPage.Default.BackupFileKeepCount == 0;
        }
    }
}
