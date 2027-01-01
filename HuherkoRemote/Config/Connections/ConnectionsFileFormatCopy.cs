using System;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Xml;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>
    /// Keeps a copy of a connections file before it is saved in a newer format, which the versions
    /// of mRemoteNG that wrote it cannot open. The copy is named after the format it is in, such as
    /// confCons.xml.v2.6.bak, or confCons.xml.vlegacy.bak when the file does not say, and the pruning
    /// of the rolling backups skips it whatever the backup file name format is. It is made whether or
    /// not rolling backups are turned on.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class ConnectionsFileFormatCopy
    {
        private const string Suffix = ".bak";

        // For a file with no version that can be read: formats up to 2.5 could encrypt the whole file.
        private const string UnknownFormatName = "legacy";

        private const int MaxCopiesPerFormat = 100;

        /// <summary>
        /// Makes sure there is a copy of filePath as it is now, when saving it in newVersion would
        /// change its format. A copy is never replaced: if the one named after the format holds
        /// something else, another is made, named confCons.xml.v2.6-2.bak and so on.
        /// </summary>
        /// <returns>The path of the copy, or null when the file needs none.</returns>
        /// <exception cref="IOException">
        /// The file needs a copy and none could be made or read back. It must not be overwritten then.
        /// </exception>
        public static string? KeepIfUpgrading(string filePath, Version newVersion)
        {
            ArgumentNullException.ThrowIfNull(newVersion);
            if (!File.Exists(filePath)) return null;

            Version oldVersion;
            using (StreamReader reader = File.OpenText(filePath))
                oldVersion = ReadVersion(reader);
            if (oldVersion != null && oldVersion >= newVersion) return null;

            byte[] content = File.ReadAllBytes(filePath);
            return content.Length == 0 ? null : Keep(filePath, oldVersion, content);
        }

        /// <summary>Makes sure there is a copy of filePath as it is now, whatever its format is.</summary>
        /// <returns>The path of the copy.</returns>
        /// <exception cref="IOException">No copy could be made or read back.</exception>
        internal static string Keep(string filePath)
        {
            using StreamReader reader = File.OpenText(filePath);
            Version version = ReadVersion(reader);
            reader.Close();
            return Keep(filePath, version, File.ReadAllBytes(filePath));
        }

        private static string Keep(string filePath, Version version, byte[] content)
        {
            string formatName = version?.ToString(2) ?? UnknownFormatName;
            for (int number = 1; number <= MaxCopiesPerFormat; number++)
            {
                string numberPart = number == 1 ? "" : "-" + number.ToString(CultureInfo.InvariantCulture);
                string copyPath = $"{filePath}.v{formatName}{numberPart}{Suffix}";
                PathValidator.ValidatePathOrThrow(copyPath, nameof(copyPath));

                if (!File.Exists(copyPath))
                {
                    WriteNewFile(copyPath, content);
                    return copyPath;
                }

                if (Holds(copyPath, content)) return copyPath;
            }

            throw new IOException($"There are already {MaxCopiesPerFormat} copies of {filePath} in format {formatName}; remove the ones no longer needed.");
        }

        /// <summary>
        /// True when candidatePath is a copy this class made of filePath, named filePath.vX.Y.bak,
        /// filePath.vlegacy.bak, or either with a number after the format, such as filePath.vX.Y-2.bak.
        /// </summary>
        internal static bool IsCopyOf(string filePath, string candidatePath)
        {
            string prefix = Path.GetFileName(filePath) + ".v";
            string name = Path.GetFileName(candidatePath);
            if (name.Length <= prefix.Length + Suffix.Length
                || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || !name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
                return false;

            string format = name.Substring(prefix.Length, name.Length - prefix.Length - Suffix.Length);
            int dash = format.IndexOf('-');
            if (dash >= 0)
            {
                if (!int.TryParse(format.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 2)
                    return false;
                format = format.Substring(0, dash);
            }

            return format.Equals(UnknownFormatName, StringComparison.OrdinalIgnoreCase)
                   || (Version.TryParse(format, out Version parsed) && parsed.Build == -1);
        }

        /// <summary>
        /// Reads ConfVersion from the root element only. Null when the content is not XML, as in
        /// files that old versions encrypted whole, or has no version that can be read.
        /// </summary>
        internal static Version ReadVersion(TextReader content)
        {
            XmlReaderSettings settings = new()
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            };
            try
            {
                using XmlReader reader = XmlReader.Create(content, settings);
                if (reader.MoveToContent() != XmlNodeType.Element) return null;
                string value = reader.GetAttribute("ConfVersion")?.Replace(",", ".");
                return Version.TryParse(value, out Version version) ? version : null;
            }
            catch (XmlException)
            {
                return null;
            }
        }

        // The copy gets its name only once all of it is on disk, so a name never stands for part of a file.
        private static void WriteNewFile(string path, byte[] content)
        {
            string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(content, 0, content.Length);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }

            if (!Holds(path, content))
                throw new IOException($"The copy {path} does not match the file it was made from.");
        }

        private static bool Holds(string path, byte[] content) => File.ReadAllBytes(path).AsSpan().SequenceEqual(content);
    }
}
