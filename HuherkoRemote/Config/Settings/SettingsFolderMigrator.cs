using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App.Initialization;
using HuherkoRemote.Messages;

namespace HuherkoRemote.Config.Settings
{
    /// <summary>
    /// Finds the options of mRemoteNG 1.77 and later, and of the development builds of Huherko Remote that were numbered like
    /// it, on the first start of a version of Huherko Remote with numbers of its own. .NET keeps them in
    /// <c>%LOCALAPPDATA%\&lt;company&gt;\mRemoteNG_Url_&lt;hash of the program path&gt;\&lt;version&gt;\user.config</c>,
    /// and the roaming ones under the same path in %APPDATA%. Company and program have other names now, so the
    /// newest file of the old folders is copied beside the new one, where the upgrade of the settings takes it
    /// from. The folder of mRemoteNG stays as it is: it keeps its options.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class SettingsFolderMigrator
    {
        /// <summary>
        /// The company names of mRemoteNG since 2025 and before, as .NET writes them. Windows leaves the dot
        /// at the end of "Profi-KOM Ltd." out of the folder name by itself. "Huherko" had a program with the old
        /// name in unreleased builds.
        /// </summary>
        internal static readonly string[] EarlierCompanyFolders = ["Profi-KOM_Ltd.", "mRemoteNG", "Huherko"];

        /// <summary>
        /// The upgrade only takes options of a lower version, and mRemoteNG and the development builds have higher ones. So
        /// theirs are kept under this one, which no build has.
        /// </summary>
        internal static readonly Version TakenOver = new(1, 0, 0, 0);

        /// <summary>
        /// Called while the options still have to be carried over, so a user.config of the current version
        /// is one that a start without them has written.
        /// </summary>
        /// <returns>False if earlier options may be there but could not be copied.</returns>
        public static bool CopyIfNeeded(MessageCollector messageCollector)
        {
            bool succeeded = true;
            foreach (ConfigurationUserLevel level in new[] { ConfigurationUserLevel.PerUserRoamingAndLocal, ConfigurationUserLevel.PerUserRoaming })
            {
                try
                {
                    string? source = Copy(ConfigurationManager.OpenExeConfiguration(level).FilePath);
                    if (source != null)
                        messageCollector.AddMessage(MessageClass.InformationMsg, $"Copied the options from {source}", true);
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    messageCollector.AddExceptionMessage("Copying the earlier options failed", ex);
                }
            }

            return succeeded;
        }

        /// <summary>
        /// Copies the newest user.config of a development build, or else of the old company folders, into the application folder
        /// of <paramref name="userConfigPath"/>, unless that has a file of an earlier version with numbers like the current one.
        /// </summary>
        /// <returns>The file copied, or null.</returns>
        internal static string? Copy(string userConfigPath, EarlierPaths? paths = null)
        {
            DirectoryInfo? versionFolder = Directory.GetParent(userConfigPath);
            DirectoryInfo? appFolder = versionFolder?.Parent;
            DirectoryInfo? root = appFolder?.Parent?.Parent;
            if (versionFolder == null || appFolder == null || root == null
                || !Version.TryParse(versionFolder.Name, out Version? current))
                return null;

            bool hasOwn = OptionsIn(appFolder).Any(options => options.Version > TakenOver && options.Version < current && !IsEarlierNumbering(options.Version));

            string target = Path.Combine(appFolder.FullName, TakenOver.ToString(), "user.config");
            List<(Version Version, FileInfo File)> development = OptionsIn(appFolder).Where(options => IsEarlierNumbering(options.Version)).ToList();
            if (development.Count > 0)
            {
                FileInfo latest = development.MaxBy(options => options.Version).File;
                if (!hasOwn) CopyTo(latest, target);
                // Otherwise a later version above 1.78 would take these again, over the options changed since then.
                foreach (DirectoryInfo folder in development.Select(options => options.File.Directory!))
                    folder.MoveTo(FreeName(Path.Combine(appFolder.FullName, $"development-{folder.Name}")));
                return hasOwn ? null : latest.FullName;
            }

            if (hasOwn || File.Exists(target)) return null;

            // One folder per path of the program, so there can be several.
            var newest = EarlierCompanyFolders
                .Select(company => new DirectoryInfo(Path.Combine(root.FullName, company)))
                .Where(company => company.Exists)
                .SelectMany(company => company.EnumerateDirectories("mRemoteNG_*"))
                .SelectMany(OptionsIn)
                .OrderByDescending(candidate => candidate.Version)
                .ThenByDescending(candidate => candidate.File.LastWriteTimeUtc)
                .FirstOrDefault();
            if (newest.File == null) return null;

            CopyTo(newest.File, target, copy => EarlierOptionsConverter.Convert(copy, paths ?? EarlierPaths.OfThisUser()));
            return newest.File.FullName;
        }

        /// <summary>
        /// Whether a folder in that of Huherko Remote is from before its versions started at 1.0.0: the development builds were
        /// 1.78.3, and kept copies of the options of mRemoteNG under the version of these.
        /// </summary>
        private static bool IsEarlierNumbering(Version version) => version.Major == 1 && version.Minor >= 77;

        private static IEnumerable<(Version Version, FileInfo File)> OptionsIn(DirectoryInfo appFolder) => !appFolder.Exists ? [] :
            appFolder.EnumerateDirectories()
                .Select(folder => (
                    Version: Version.TryParse(folder.Name, out Version? version) ? version : null,
                    File: new FileInfo(Path.Combine(folder.FullName, "user.config"))))
                .Where(options => options.Version != null && options.File.Exists)
                .Select(options => (options.Version!, options.File));

        private static void CopyTo(FileInfo source, string target, Action<string>? convert = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // A copy that stops halfway must not look like the options of an earlier version.
            string unfinished = target + ".tmp";
            source.CopyTo(unfinished, true);
            File.SetAttributes(unfinished, FileAttributes.Normal);
            convert?.Invoke(unfinished);
            File.Move(unfinished, target, true);
        }

        private static string FreeName(string folder)
        {
            string name = folder;
            for (int i = 2; Directory.Exists(name); i++) name = $"{folder}-{i}";
            return name;
        }
    }
}
