using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.App;
using HuherkoRemote.Messages;

namespace HuherkoRemote.Connection.Protocol
{
    /// <summary>
    /// Deletes the files with which earlier versions handed a private key from a password vault to PuTTY, and which a crash
    /// has left behind. Now <see cref="PuttyKeyPipe"/> does that without a file. The name of a file begins with the process
    /// that wrote it, so that a running instance of an earlier version keeps its files.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class TemporaryKeyFile
    {
        private static readonly TimeSpan EarlierFileAge = TimeSpan.FromDays(1);

        internal static string Folder => Path.Combine(Path.GetTempPath(), "HuherkoRemote_Keys");

        internal static void DeleteLeftovers()
        {
            try
            {
                DeleteLeftovers(Folder, IsRunning);
                DeleteEarlierLeftovers(Path.GetTempPath());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage("Deleting old temporary keys failed", ex);
            }
        }

        /// <param name="isRunning">Whether this process has written a file of this time and still runs.</param>
        internal static void DeleteLeftovers(string folder, Func<int, DateTime, bool> isRunning)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder, "*.ppk"))
            {
                if (!int.TryParse(Path.GetFileName(file).Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int process)
                    || !isRunning(process, File.GetCreationTimeUtc(file)))
                    Delete(file);
            }
        }

        /// <summary>
        /// Earlier versions put the files directly into the temporary folder, under a random name of .NET. Their mark as a
        /// temporary file and their content tell them from the keys of the user.
        /// </summary>
        internal static void DeleteEarlierLeftovers(string folder)
        {
            foreach (string file in Directory.GetFiles(folder, "*.ppk")
                         .Where(file => Regex.IsMatch(Path.GetFileName(file), @"^[a-z0-9]{8}\.[a-z0-9]{3}\.ppk$")
                                        && File.GetAttributes(file).HasFlag(FileAttributes.Temporary)
                                        && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > EarlierFileAge
                                        && File.ReadLines(file).FirstOrDefault()?.StartsWith("PuTTY-User-Key-File-", StringComparison.Ordinal) == true))
                Delete(file);
        }

        private static void Delete(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, $"Error deleting temporary PuTTY private key '{file}': {ex.Message}", true);
            }
        }

        private static bool IsRunning(int processId, DateTime fileTime)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                using Process current = Process.GetCurrentProcess();
                // Windows gives the number of an ended process to a new one, which started after the file was written.
                return process.ProcessName == current.ProcessName && process.StartTime.ToUniversalTime() <= fileTime;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return false;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // The process of someone else cannot have written into this folder.
                return false;
            }
        }
    }
}
