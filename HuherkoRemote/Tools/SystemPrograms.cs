using System;
using System.IO;
using System.Runtime.Versioning;

namespace HuherkoRemote.Tools
{
    /// <summary>
    /// The full paths of programs that come with Windows. For a bare file name, Windows would look in the current
    /// directory before its own folders, and that can be the folder of any file that was opened.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SystemPrograms
    {
        internal static string Notepad => Path.Combine(Environment.SystemDirectory, "notepad.exe");

        internal static string RunDll32 => Path.Combine(Environment.SystemDirectory, "rundll32.exe");

        internal static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    }
}
