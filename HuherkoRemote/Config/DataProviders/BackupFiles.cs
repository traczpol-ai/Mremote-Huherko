using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Properties;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.DataProviders
{
    /// <summary>
    /// Where the backups of a connections file are and what they are called. Making a backup and
    /// deleting old ones both go by this, so that they always mean the same files.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class BackupFiles
    {
        internal const string DefaultNameFormat = "{0}.{1:yyyyMMdd-HHmmssffff}.backup";

        private const string DateStart = "\u0001";
        private const string DateEnd = "\u0002";
        private const int MaxNameLength = 200;

        // Added to the date when the format is too coarse for two backups, such as one with only the day.
        private const string TimeSuffixFormat = "-HHmmssffff";

        internal static bool IsDue(ConnectionsSaveReason reason)
        {
            OptionsBackupPage options = OptionsBackupPage.Default;
            return options.BackupFileKeepCount != 0
                   && ((reason.HasFlag(ConnectionsSaveReason.Save) && options.BackupConnectionsOnSave)
                       || (reason.HasFlag(ConnectionsSaveReason.Edit) && options.BackupConnectionsOnEdit)
                       || (reason.HasFlag(ConnectionsSaveReason.Exit) && options.BackupConnectionsOnExit));
        }

        /// <summary>
        /// True when the format gives a file name with the name of the connections file and the date in
        /// it. Without a date every backup would have the same name.
        /// </summary>
        internal static bool IsUsableNameFormat(string format)
        {
            if (string.IsNullOrWhiteSpace(format)) return false;

            const string sample = "confCons.xml";
            try
            {
                string first = string.Format(format, sample, new DateTime(2001, 2, 3, 4, 5, 6, 700));
                string second = string.Format(format, sample, new DateTime(2012, 11, 10, 19, 18, 17, 160));
                return first != second
                       && first.Contains(sample)
                       && first.Length <= MaxNameLength
                       && first.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
                       && !first.EndsWith('.') && !first.EndsWith(' ');
            }
            catch (FormatException)
            {
                return false;
            }
        }

        internal static string NameFor(string filePath, DateTime time, bool withTimeSuffix = false)
        {
            string suffix = withTimeSuffix ? time.ToString(TimeSuffixFormat) : "";
            return string.Format(NameFormat, Path.GetFileName(filePath), new DateArgument(time, date => date + suffix));
        }

        /// <summary>The backups of the file in a folder, the newest first.</summary>
        internal static IReadOnlyList<string> Find(string filePath, string folder)
        {
            string fileName = Path.GetFileName(filePath);
            if (string.IsNullOrEmpty(fileName) || !Directory.Exists(folder)) return [];

            Regex name = NamePattern(fileName);
            return Directory.EnumerateFiles(folder, $"*{fileName}*")
                            // A custom format such as {0}.{1}.bak also matches the copy kept before a format upgrade.
                            .Where(file => !ConnectionsFileFormatCopy.IsCopyOf(filePath, file))
                            .Select(file => (Path: file, Match: name.Match(Path.GetFileName(file))))
                            .Where(file => file.Match.Success)
                            .OrderByDescending(file => string.Concat(file.Match.Groups["date"].Captures.Select(date => date.Value)), StringComparer.Ordinal)
                            .Select(file => file.Path)
                            .ToArray();
        }

        /// <summary>The folder of the connections file itself.</summary>
        internal static string FolderBeside(string filePath) => Path.GetDirectoryName(Path.GetFullPath(filePath));

        /// <summary>
        /// The folder that was chosen in the options, or null when there is none. Earlier versions kept
        /// the path of the connections file in the same option, which is not a folder.
        /// </summary>
        internal static string ChosenFolder
        {
            get
            {
                string folder = OptionsBackupPage.Default.BackupLocation;
                return string.IsNullOrWhiteSpace(folder)
                       || File.Exists(folder)
                       || string.Equals(folder, OptionsConnectionsPage.Default.ConnectionFilePath, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : folder;
            }
        }

        internal static bool IsUsableFolder(string folder) =>
            Path.IsPathFullyQualified(folder) && PathValidator.IsValidPath(folder) && Directory.Exists(folder);

        /// <summary>
        /// The folder for the backups of one file inside the chosen one. Files with the same name from
        /// other folders or computers can use the chosen folder too, and deleting old backups of one
        /// must not delete those of another.
        /// </summary>
        internal static string FolderInside(string chosenFolder, string filePath)
        {
            string fullPath = Path.GetFullPath(filePath);
            if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosenFolder)),
                              Path.TrimEndingDirectorySeparator(FolderBeside(fullPath)), StringComparison.OrdinalIgnoreCase))
                return FolderBeside(fullPath);

            // A network path is the same file from every computer.
            string origin = fullPath.StartsWith(@"\\", StringComparison.Ordinal) ? fullPath : Environment.MachineName + "|" + fullPath;
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(origin.ToUpperInvariant()));
            return Path.Combine(chosenFolder, $"{Path.GetFileName(fullPath)}-{Convert.ToHexString(hash, 0, 4)}");
        }

        private static string NameFormat
        {
            get
            {
                string format = OptionsBackupPage.Default.BackupFileNameFormat;
                return IsUsableNameFormat(format) ? format : DefaultNameFormat;
            }
        }

        // The date can only be recognised by its shape: a digit for a digit and a letter for a letter.
        private static Regex NamePattern(string fileName)
        {
            string name = string.Format(NameFormat, fileName, new DateArgument(DateTime.Now, date => DateStart + date + DateEnd));
            StringBuilder pattern = new("^");
            foreach (string part in Regex.Split(name, $"({DateStart}[^{DateEnd}]*{DateEnd})"))
            {
                if (!part.StartsWith(DateStart, StringComparison.Ordinal))
                {
                    pattern.Append(Regex.Escape(part));
                    continue;
                }

                string shape = Regex.Replace(part[1..^1], @"\d+|\p{L}+|.", match =>
                    char.IsDigit(match.Value[0]) ? @"\d+" : char.IsLetter(match.Value[0]) ? @"\p{L}+" : Regex.Escape(match.Value));
                pattern.Append("(?<date>").Append(shape).Append(@"(?:-\d{10})?)");
            }

            return new Regex(pattern.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private sealed class DateArgument(DateTime time, Func<string, string> change) : IFormattable
        {
            public string ToString(string format, IFormatProvider provider) => change(time.ToString(format, provider));

            public override string ToString() => ToString(null, null);
        }
    }
}
