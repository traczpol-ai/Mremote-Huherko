using System;
using System.IO;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.App.Info;

namespace HuherkoRemote.App.Initialization
{
    /// <summary>
    /// Where mRemoteNG 1.77 and later keeps its data, and where the copies of its files are now. The names
    /// of mRemoteNG are on this computer already, so they must stay as they are here.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed record EarlierPaths(string EarlierRoaming, string EarlierLocal, string Current)
    {
        internal const string DataFolderName = "mRemoteNG Connection Manager";
        internal const string ExecutableName = "mRemoteNG.exe";
        internal const string PortableOptionsName = "mRemoteNG.settings";

        /// <summary>Data files with the name of mRemoteNG, and what SQLite adds to the name of a database.</summary>
        private static readonly Regex EarlierFileName = new(
            @"^mremoteng\.(?=(settings\.db|options\.db|profiles\.db|keystore\.json|dpapi\.bin)(-wal|-journal)?$)",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

        public static EarlierPaths OfThisUser() => new(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), DataFolderName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DataFolderName),
            SettingsFileInfo.SettingsPath);

        /// <summary>The name of a copied file: mremoteng.profiles.db becomes HuherkoRemote.profiles.db.</summary>
        internal static string NewFileName(string name) => EarlierFileName.Replace(name, "HuherkoRemote.");

        /// <summary>
        /// mRemoteNG opens the connections file of %LOCALAPPDATA% if there is one there and one in %APPDATA%, so
        /// the first one keeps its name.
        /// </summary>
        internal const string SecondConnectionsFileName = "confCons.roaming.xml";

        /// <summary>The name for a file of %LOCALAPPDATA% if %APPDATA% has one of the same name: confCons.local.xml.</summary>
        internal static string LocalFileName(string name) => Path.ChangeExtension(name, ".local" + Path.GetExtension(name));

        /// <summary>Whether the path leads into a data folder of mRemoteNG.</summary>
        internal bool IsEarlier(string path) => RelativeTo(EarlierRoaming, path) != null || RelativeTo(EarlierLocal, path) != null;

        /// <summary>The copy of a file from a data folder of mRemoteNG, or null if there is none.</summary>
        /// <param name="copies">The folder that has the copies until they are moved to <see cref="Current"/>.</param>
        internal string? FindCopy(string path, string? copies = null)
        {
            copies ??= Current;
            string? relative = RelativeTo(EarlierLocal, path);
            if (relative != null && File.Exists(Path.Combine(copies, LocalFileName(relative))))
                return Path.Combine(Current, LocalFileName(relative));

            if (relative == null)
            {
                relative = RelativeTo(EarlierRoaming, path);
                if (relative == null) return null;
                if (relative.Equals(ConnectionsFileInfo.DefaultConnectionsFile, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.Combine(copies, SecondConnectionsFileName)))
                    return Path.Combine(Current, SecondConnectionsFileName);
            }

            relative = Path.Combine(Path.GetDirectoryName(relative)!, NewFileName(Path.GetFileName(relative)));
            return File.Exists(Path.Combine(copies, relative)) ? Path.Combine(Current, relative) : null;
        }

        private static string? RelativeTo(string folder, string path)
        {
            if (!Path.IsPathFullyQualified(path)) return null;
            try
            {
                string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(path);
                return full.Length > root.Length && full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full[root.Length..] : null;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }
    }
}
