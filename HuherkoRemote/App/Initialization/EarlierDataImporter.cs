using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Messages;
using Microsoft.Data.Sqlite;

namespace HuherkoRemote.App.Initialization
{
    /// <summary>
    /// Copies the data of mRemoteNG on the first start of Huherko Remote: connections and their backups, external
    /// tools, layout, themes, credential repositories, user profiles, known SSH hosts and stored keys. The options
    /// in user.config are the task of <see cref="SettingsFolderMigrator"/>.
    /// <para>
    /// The files of mRemoteNG are only read. The copies are made in a folder of their own, which gets its final
    /// name when it is complete. Whatever interrupts that, the next start begins again. Nothing is copied if
    /// Huherko Remote has data already.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class EarlierDataImporter
    {
        internal const string NoteFileName = "imported-from-mRemoteNG.txt";
        private const string UnfinishedSuffix = ".import";
        private const string CredentialRepositoriesFileName = "credentialRepositories.xml";
        private const int Attempts = 3;

        /// <returns>The reason if data of mRemoteNG is there and could not be copied, otherwise null.</returns>
        public static string? ImportIfNeeded(MessageCollector messageCollector)
        {
            // Two programs that are started at the same time must not copy into the same folder.
            using Mutex mutex = new(false, "HuherkoRemote_DataImport");
            bool owned = false;
            try
            {
                owned = Wait(mutex);
                int copied = Runtime.IsPortableEdition
                    ? ImportPortable(SettingsFileInfo.SettingsPath)
                    : Import(EarlierPaths.OfThisUser());
                if (copied > 0)
                    messageCollector.AddMessage(MessageClass.InformationMsg,
                        $"Copied {copied} files of mRemoteNG to {SettingsFileInfo.SettingsPath}", true);
                return null;
            }
            catch (Exception ex)
            {
                messageCollector.AddExceptionMessage("Copying the data of mRemoteNG failed", ex);
                return ex.Message;
            }
            finally
            {
                if (owned) mutex.ReleaseMutex();
            }
        }

        private static bool Wait(Mutex mutex)
        {
            try
            {
                return mutex.WaitOne(TimeSpan.FromMinutes(2)) ? true : throw new IOException("Another program is copying the data.");
            }
            catch (AbandonedMutexException)
            {
                // The other program ended while copying. This one starts anew.
                return true;
            }
        }

        /// <returns>The number of files copied.</returns>
        internal static int Import(EarlierPaths paths)
        {
            if (Directory.Exists(paths.Current) && Directory.EnumerateFileSystemEntries(paths.Current).Any()) return 0;

            for (int attempt = 1; ; attempt++)
            {
                List<FileInfo> roaming = FilesOf(paths.EarlierRoaming);
                List<FileInfo> local = FilesOf(paths.EarlierLocal);
                if (roaming.Count + local.Count == 0) return 0;

                string unfinished = paths.Current.TrimEnd(Path.DirectorySeparatorChar) + UnfinishedSuffix;
                DeleteFolder(unfinished);
                Directory.CreateDirectory(unfinished);
                try
                {
                    Copy(roaming, paths.EarlierRoaming, unfinished, false);
                    if (File.Exists(Path.Combine(paths.EarlierLocal, ConnectionsFileInfo.DefaultConnectionsFile))
                        && File.Exists(Path.Combine(unfinished, ConnectionsFileInfo.DefaultConnectionsFile)))
                        File.Move(Path.Combine(unfinished, ConnectionsFileInfo.DefaultConnectionsFile), Path.Combine(unfinished, EarlierPaths.SecondConnectionsFileName));
                    Copy(local, paths.EarlierLocal, unfinished, true);
                    if (roaming.Concat(local).Any(HasChanged))
                    {
                        if (attempt < Attempts)
                        {
                            Thread.Sleep(500);
                            continue;
                        }

                        throw new IOException("mRemoteNG changed its files while they were being copied.");
                    }

                    UpdateCredentialRepositories(unfinished, path => paths.FindCopy(path, unfinished));
                    UpdateProfiles(unfinished, path => paths.FindCopy(path, unfinished));
                    File.WriteAllText(Path.Combine(unfinished, NoteFileName),
                        $"Huherko Remote copied {roaming.Count + local.Count} files of mRemoteNG to this folder on {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC, from:\r\n"
                        + $"{paths.EarlierRoaming}\r\n{paths.EarlierLocal}\r\n"
                        + "The original files were not changed. This file is only a note and can be deleted.\r\n");

                    if (Directory.Exists(paths.Current)) Directory.Delete(paths.Current);
                    Directory.Move(unfinished, paths.Current);
                    return roaming.Count + local.Count;
                }
                finally
                {
                    DeleteFolder(unfinished);
                }
            }
        }

        /// <summary>
        /// The portable edition keeps its data beside the program. After Huherko Remote was unpacked over mRemoteNG,
        /// or the files of mRemoteNG were copied beside it, only the files with the name of mRemoteNG need a copy
        /// under the new name. The options come last: once they are there, nothing is copied any more.
        /// </summary>
        internal static int ImportPortable(string folder)
        {
            string earlierOptions = Path.Combine(folder, EarlierPaths.PortableOptionsName);
            string options = Path.Combine(folder, "HuherkoRemote.settings");
            if (File.Exists(options)) return 0;

            int copied = 0;
            // A database after its write-ahead log, which belongs to exactly this state of the database.
            foreach (FileInfo file in FilesOf(folder, SearchOption.TopDirectoryOnly).OrderByDescending(file => file.Name.Length))
            {
                string name = EarlierPaths.NewFileName(file.Name);
                string target = Path.Combine(folder, name);
                bool isLog = name.EndsWith("-wal", StringComparison.OrdinalIgnoreCase);
                if (name == file.Name || File.Exists(isLog ? target[..^4] : target)) continue;

                CopyFile(file.FullName, target, isLog);
                copied++;
            }

            if (!File.Exists(earlierOptions)) return copied;

            // The files may come from another folder, to which these lists still lead.
            UpdateCredentialRepositories(folder, path => EarlierOptionsConverter.BesideTheProgram(path, folder));
            UpdateProfiles(folder, path => EarlierOptionsConverter.BesideTheProgram(path, folder));

            string unfinished = options + UnfinishedSuffix;
            File.Copy(earlierOptions, unfinished, true);
            File.SetAttributes(unfinished, FileAttributes.Normal);
            EarlierOptionsConverter.ConvertPortable(unfinished, folder);
            File.Move(unfinished, options);
            return copied + 1;
        }

        private static void CopyFile(string source, string target, bool overwrite)
        {
            string unfinished = target + UnfinishedSuffix;
            File.Copy(source, unfinished, true);
            File.SetAttributes(unfinished, FileAttributes.Normal);
            File.Move(unfinished, target, overwrite);
        }

        /// <summary>Every file but logs, the shared memory of SQLite, which SQLite makes anew, and rests of an import.</summary>
        private static List<FileInfo> FilesOf(string folder, SearchOption option = SearchOption.AllDirectories) =>
            Directory.Exists(folder)
                ? new DirectoryInfo(folder).EnumerateFiles("*", option)
                    .Where(file => !Regex.IsMatch(file.Name, @"(\.log(\.\d+)?|-shm|\.import)$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
                    .ToList()
                : [];

        private static void Copy(List<FileInfo> files, string source, string target, bool local)
        {
            foreach (FileInfo file in files)
            {
                string relative = Path.GetRelativePath(source, file.FullName);
                string copy = Path.Combine(target, Path.GetDirectoryName(relative)!, EarlierPaths.NewFileName(file.Name));
                if (local && File.Exists(copy)) copy = Path.Combine(target, EarlierPaths.LocalFileName(relative));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                file.CopyTo(copy);
                File.SetAttributes(copy, FileAttributes.Normal);
            }
        }

        private static bool HasChanged(FileInfo file)
        {
            FileInfo now = new(file.FullName);
            return !now.Exists || now.Length != file.Length || now.LastWriteTimeUtc != file.LastWriteTimeUtc;
        }

        /// <summary>The list of credential repositories has the full path of each file.</summary>
        private static void UpdateCredentialRepositories(string copies, Func<string, string?> findCopy)
        {
            string file = Path.Combine(copies, CredentialRepositoriesFileName);
            if (!File.Exists(file)) return;

            XDocument document;
            try
            {
                document = XDocument.Load(file, LoadOptions.PreserveWhitespace);
            }
            catch (System.Xml.XmlException)
            {
                return; // Unreadable for mRemoteNG too. The copy stays as it is.
            }

            bool changed = false;
            foreach (XAttribute source in document.Descendants().Attributes("Source"))
            {
                if (findCopy(source.Value) is not { } copy || copy == source.Value) continue;
                source.Value = copy;
                changed = true;
            }

            if (changed) document.Save(file, SaveOptions.DisableFormatting);
        }

        /// <summary>The list of profiles has the full path of each database with connections.</summary>
        private static void UpdateProfiles(string copies, Func<string, string?> findCopy)
        {
            string file = Path.Combine(copies, SqliteUserProfileStore.DatabaseFileName);
            if (!File.Exists(file)) return;

            try
            {
                UpdateProfileDatabase(file, findCopy);
            }
            catch (SqliteException)
            {
                // Damaged for mRemoteNG too. The program reports it when the user opens the profiles.
            }
        }

        private static void UpdateProfileDatabase(string file, Func<string, string?> findCopy)
        {
            SqliteConnectionStringBuilder builder = new() { DataSource = file, Mode = SqliteOpenMode.ReadWrite, Pooling = false };
            using SqliteConnection connection = new(builder.ToString());
            connection.Open();

            List<(string Id, string Path)> profiles = [];
            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'connection_profiles';";
                if (Convert.ToInt64(command.ExecuteScalar()) == 0) return;
                command.CommandText = "SELECT id, database_path FROM connection_profiles;";
                using SqliteDataReader reader = command.ExecuteReader();
                while (reader.Read()) profiles.Add((reader.GetString(0), reader.GetString(1)));
            }

            using SqliteTransaction transaction = connection.BeginTransaction();
            foreach ((string id, string path) in profiles)
            {
                if (findCopy(path) is not { } copy || copy == path) continue;
                using SqliteCommand command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "UPDATE connection_profiles SET database_path = @path WHERE id = @id;";
                command.Parameters.AddWithValue("@path", copy);
                command.Parameters.AddWithValue("@id", id);
                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }

        /// <summary>Deletes the folder of an unfinished import, never one of mRemoteNG.</summary>
        private static void DeleteFolder(string unfinished)
        {
            if (Directory.Exists(unfinished)) Directory.Delete(unfinished, true);
        }
    }
}
