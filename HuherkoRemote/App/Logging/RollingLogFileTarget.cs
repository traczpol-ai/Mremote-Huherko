using System;
using System.Globalization;
using System.IO;
using System.Text;
using NLog;
using NLog.Common;
using NLog.Targets;

namespace HuherkoRemote.App.Logging
{
    /// <summary>
    /// Appends messages to the log file. A log that has reached <see cref="MaxFileSize"/> becomes name.log.1, name.log.1
    /// becomes name.log.2 and so on. The file target of NLog has no such names, which users and scripts know.
    /// </summary>
    public class RollingLogFileTarget : TargetWithLayout
    {
        private static readonly Encoding FileEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        private FileStream _stream;

        public long MaxFileSize { get; set; } = 10 * 1024 * 1024;

        /// <summary>How many numbered files are kept. A negative number keeps all of them.</summary>
        public int MaxBackups { get; set; } = 5;

        /// <summary>An open log cannot be written by another program; closed after every message, it can.</summary>
        public bool KeepFileOpen { get; set; } = true;

        /// <summary>Internal, so that the configuration file cannot set it: the path comes from the options only.</summary>
        internal string FilePath { get; set; }

        /// <summary>Set while the messages go to a syslog server instead.</summary>
        internal bool Suspended { get; set; }

        protected override void InitializeTarget()
        {
            base.InitializeTarget();

            // Creates the file, as the options promise it, and not only with the first message.
            // A failure must not disable the target: each message tries again.
            TryOpen();
            if (!KeepFileOpen) CloseFile();
        }

        protected override void CloseTarget()
        {
            CloseFile();
            base.CloseTarget();
        }

        protected override void Write(LogEventInfo logEvent)
        {
            if (Suspended || (_stream == null && !TryOpen())) return;

            byte[] line = FileEncoding.GetBytes(RenderLogEvent(Layout, logEvent) + Environment.NewLine);
            try
            {
                if (_stream.Length >= MaxFileSize && !Roll()) return;
                _stream.Write(line);
            }
            catch (IOException)
            {
                // For example a network drive that is gone. The next message opens the file again.
                CloseFile();
                throw;
            }

            if (!KeepFileOpen) CloseFile();
        }

        private bool TryOpen()
        {
            if (string.IsNullOrEmpty(FilePath)) return false;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? FilePath);
                // Without a buffer, every message is in the file even if the application crashes.
                _stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read, bufferSize: 0);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                InternalLogger.Error(ex, "The log {0} cannot be opened", FilePath);
                return false;
            }
        }

        private bool Roll()
        {
            CloseFile();
            try
            {
                MoveToBackups();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Somebody has one of the files open. Until that ends, the log grows beyond its size instead of losing messages.
                InternalLogger.Warn(ex, "The log {0} cannot be renamed", FilePath);
            }

            return TryOpen();
        }

        private void MoveToBackups()
        {
            if (MaxBackups == 0)
            {
                File.Delete(FilePath);
                return;
            }

            // Only the files up to the first free number have to move.
            int last = 1;
            while (last != MaxBackups && File.Exists(BackupPath(last))) last++;

            File.Delete(BackupPath(last));
            for (int number = last - 1; number >= 1; number--)
                File.Move(BackupPath(number), BackupPath(number + 1));
            File.Move(FilePath, BackupPath(1));
        }

        private string BackupPath(int number) => FilePath + "." + number.ToString(CultureInfo.InvariantCulture);

        private void CloseFile()
        {
            _stream?.Dispose();
            _stream = null;
        }
    }
}
