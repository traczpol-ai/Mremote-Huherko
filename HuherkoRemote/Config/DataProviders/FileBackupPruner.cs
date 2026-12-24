using System;
using System.IO;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Messages;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.DataProviders
{
    public class FileBackupPruner
    {
        public void PruneBackupFiles(string filePath, int maxBackupsToKeep)
        {
            PathValidator.ValidatePathOrThrow(filePath, nameof(filePath));

            string fileName = Path.GetFileName(filePath);
            string directoryName = Path.GetDirectoryName(filePath);

            if (string.IsNullOrEmpty(fileName) || string.IsNullOrEmpty(directoryName))
                return;

            string searchPattern = string.Format(Properties.OptionsBackupPage.Default.BackupFileNameFormat, fileName, "*");
            // A custom format such as {0}.{1}.bak also matches the copy kept before a format upgrade.
            string[] files = Directory.GetFiles(directoryName, searchPattern)
                                      .Where(f => !ConnectionsFileFormatCopy.IsCopyOf(filePath, f))
                                      .ToArray();

            if (files.Length <= maxBackupsToKeep)
                return;

            System.Collections.Generic.IEnumerable<string> filesToDelete = files
                                .OrderByDescending(s => s)
                                .Skip(maxBackupsToKeep);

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