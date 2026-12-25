using System;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using HuherkoRemote.App;

namespace HuherkoRemote.Connection.Protocol.Http
{
    /// <summary>
    /// The folders in which WebView2 keeps the cookies and the cache of one connection each. The browser is a process of
    /// its own that keeps files in the folder open, for a while even after the control is gone.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class BrowserProfileFolder
    {
        private const string DeletedSuffix = ".deleted";

        private static readonly TimeSpan BrowserExitTimeout = TimeSpan.FromSeconds(30);

        internal static string Root => Path.Combine(Path.GetTempPath(), "HuherkoRemote_WebView2");

        internal static string Create() => Path.Combine(Root, Guid.NewGuid().ToString());

        /// <summary>Deletes the folder as soon as the browser has ended. If that takes too long, the next start does it.</summary>
        internal static async Task<bool> DeleteWhenUnusedAsync(string folder)
        {
            long end = Environment.TickCount64 + (long)BrowserExitTimeout.TotalMilliseconds;
            while (!TryDelete(folder))
            {
                if (Environment.TickCount64 >= end) return false;
                await Task.Delay(500).ConfigureAwait(false);
            }

            return true;
        }

        /// <summary>Deletes what earlier sessions left behind, for instance after a crash.</summary>
        internal static void DeleteUnused(string root)
        {
            try
            {
                if (!Directory.Exists(root)) return;
                foreach (string folder in Directory.GetDirectories(root))
                    TryDelete(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage("Deleting old browser profiles failed", ex);
            }
        }

        /// <returns>False if a browser still uses the folder, which is unchanged then.</returns>
        internal static bool TryDelete(string folder)
        {
            try
            {
                // Windows does not rename a folder with open files, so the profile of a running browser, which may belong
                // to another instance of the program, does not lose the files that happen to be closed.
                string renamed = folder.EndsWith(DeletedSuffix, StringComparison.Ordinal) ? folder : folder + DeletedSuffix;
                if (renamed != folder && Directory.Exists(folder)) Directory.Move(folder, renamed);
                if (Directory.Exists(renamed)) Directory.Delete(renamed, true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
