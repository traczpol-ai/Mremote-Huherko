using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App.Initialization;
using HuherkoRemote.Messages;

namespace HuherkoRemote.Config.Settings
{
    /// <summary>
    /// Finds the options of mRemoteNG 1.77 and later on the first start of Huherko Remote. .NET keeps them in
    /// <c>%LOCALAPPDATA%\&lt;company&gt;\mRemoteNG_Url_&lt;hash of the program path&gt;\&lt;version&gt;\user.config</c>,
    /// and the roaming ones under the same path in %APPDATA%. Company and program have other names now, so the
    /// newest file of the old folders is copied beside the new one, where the upgrade of the settings takes it
    /// from. The old folder stays as it is: mRemoteNG keeps its options.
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
        /// Called while the options still have to be carried over, so a user.config of the current version
        /// is one that a start without them has written.
        /// </summary>
        /// <returns>False if options of mRemoteNG may be there but could not be copied.</returns>
        public static bool CopyIfNeeded(MessageCollector messageCollector)
        {
            bool succeeded = true;
            foreach (ConfigurationUserLevel level in new[] { ConfigurationUserLevel.PerUserRoamingAndLocal, ConfigurationUserLevel.PerUserRoaming })
            {
                try
                {
                    string? source = Copy(ConfigurationManager.OpenExeConfiguration(level).FilePath);
                    if (source != null)
                        messageCollector.AddMessage(MessageClass.InformationMsg, $"Copied the options of mRemoteNG from {source}", true);
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    messageCollector.AddExceptionMessage("Copying the options of mRemoteNG failed", ex);
                }
            }

            return succeeded;
        }

        /// <summary>
        /// Copies the newest earlier user.config of the old company folders into the application folder of
        /// <paramref name="userConfigPath"/>, unless that has a file of an earlier version.
        /// </summary>
        /// <returns>The file copied, or null.</returns>
        internal static string? Copy(string userConfigPath, EarlierPaths? paths = null)
        {
            DirectoryInfo? versionFolder = Directory.GetParent(userConfigPath);
            DirectoryInfo? appFolder = versionFolder?.Parent;
            DirectoryInfo? root = appFolder?.Parent?.Parent;
            if (versionFolder == null || appFolder == null || root == null
                || !Version.TryParse(versionFolder.Name, out Version? current)
                || SettingsUpgrader.HasEarlierVersion(userConfigPath))
                return null;

            // One folder per path of the program, so there can be several.
            var newest = EarlierCompanyFolders
                .Select(company => new DirectoryInfo(Path.Combine(root.FullName, company)))
                .Where(company => company.Exists)
                .SelectMany(company => company.EnumerateDirectories("mRemoteNG_*"))
                .SelectMany(folder => folder.EnumerateDirectories())
                .Select(folder => (
                    Version: Version.TryParse(folder.Name, out Version? version) ? version : null,
                    File: new FileInfo(Path.Combine(folder.FullName, "user.config"))))
                .Where(candidate => candidate.Version != null && candidate.File.Exists)
                .OrderByDescending(candidate => candidate.Version)
                .ThenByDescending(candidate => candidate.File.LastWriteTimeUtc)
                .FirstOrDefault();
            if (newest.File == null) return null;

            // The upgrade only looks at lower versions, but the versions of mRemoteNG do not depend on this one.
            Version copyAs = newest.Version! < current ? newest.Version! : new Version(1, 0, 0, 0);
            string target = Path.Combine(appFolder.FullName, copyAs.ToString(), "user.config");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            // A copy that stops halfway must not look like the options of an earlier version.
            string unfinished = target + ".tmp";
            newest.File.CopyTo(unfinished, true);
            File.SetAttributes(unfinished, FileAttributes.Normal);
            EarlierOptionsConverter.Convert(unfinished, paths ?? EarlierPaths.OfThisUser());
            File.Move(unfinished, target);
            return newest.File.FullName;
        }
    }
}
