using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.DataProviders
{
    [SupportedOSPlatform("windows")]
    public class FileBackupPruner
    {
        public void PruneBackupFiles(string filePath, int maxBackupsToKeep)
        {
            PathValidator.ValidatePathOrThrow(filePath, nameof(filePath));

            if (string.IsNullOrEmpty(Path.GetFileName(filePath)) || string.IsNullOrEmpty(Path.GetDirectoryName(filePath)))
                return;

            string besideTheFile = BackupFiles.FolderBeside(filePath);
            Prune(filePath, besideTheFile, maxBackupsToKeep);

            string chosenFolder = BackupFiles.ChosenFolder;
            if (chosenFolder == null || !BackupFiles.IsUsableFolder(chosenFolder))
                return;

            string folder = BackupFiles.FolderInside(chosenFolder, filePath);
            if (folder != besideTheFile)
                Prune(filePath, folder, maxBackupsToKeep);
        }

        private static void Prune(string filePath, string folder, int maxBackupsToKeep)
        {
            string[] filesToDelete;
            try
            {
                filesToDelete = BackupFiles.Find(filePath, folder).Skip(maxBackupsToKeep).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The connections are already saved; the folder is looked at again after the next save.
                Runtime.MessageCollector.AddExceptionMessage($"Could not look for old backups in {folder}", ex, MessageClass.WarningMsg);
                return;
            }

            foreach (string file in filesToDelete)
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The connections are already saved. An old copy that cannot be deleted now, for example
                    // because another program has it open, is tried again after the next save.
                    Runtime.MessageCollector.AddExceptionMessage($"Could not delete the old backup {file}", ex, MessageClass.WarningMsg);
                }
            }
        }
    }
}
