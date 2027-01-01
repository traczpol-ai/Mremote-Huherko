using System;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;

namespace HuherkoRemote.Config.DataProviders
{
    [SupportedOSPlatform("windows")]
    public class FileDataProviderWithRollingBackup(string filePath, bool makeBackup = true) : FileDataProvider(filePath)
    {
        private readonly FileBackupCreator _fileBackupCreator = new FileBackupCreator();

        /// <summary>Writes the file in another way than the usual one.</summary>
        internal Action<string> Write { get; init; }

        public override void Save(string content)
        {
            if (makeBackup)
                _fileBackupCreator.CreateBackupFile(FilePath);
            try
            {
                (Write ?? WriteContent)(content);
            }
            catch (Exception ex) when (ex is not ConnectionsFileChangedException)
            {
                // Connection files must not report a failed write as a successful save.
                Runtime.MessageCollector.AddExceptionStackTrace($"Failed to save file {FilePath}", ex);
                throw;
            }
        }
    }
}