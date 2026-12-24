using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Xml;
using System.Xml.Linq;
using HuherkoRemote.App.Initialization;

namespace HuherkoRemote.Config.Settings
{
    /// <summary>
    /// Makes a copied options file of mRemoteNG usable for Huherko Remote. In user.config, each settings class has
    /// a section with its full name. Some options have a path in a folder that belongs to mRemoteNG.
    /// All other values stay as they are, encrypted passwords included.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class EarlierOptionsConverter
    {
        private const string EarlierNamespace = "mRemoteNG.Properties.";
        private const string Namespace = "HuherkoRemote.Properties.";

        /// <summary>Converts the copy of a user.config.</summary>
        internal static void Convert(string file, EarlierPaths paths)
        {
            if (Load(file) is not { } document) return;

            foreach (XElement section in document.Descendants().ToList())
            {
                if (section.Name.LocalName.StartsWith(EarlierNamespace, StringComparison.Ordinal))
                    section.Name = Namespace + section.Name.LocalName[EarlierNamespace.Length..];
                else if (section.Name == "section" && section.Attribute("name") is { } name
                         && name.Value.StartsWith(EarlierNamespace, StringComparison.Ordinal))
                    name.Value = Namespace + name.Value[EarlierNamespace.Length..];
            }

            foreach (string option in new[] { "ConnectionFilePath", "BackupLocation", "CustomConsPath" })
            {
                Change(document, option, value =>
                    // Without a copy the default applies: Huherko Remote must not write into the folder of mRemoteNG.
                    paths.IsEarlier(value) ? paths.FindCopy(value) : value);
            }

            Change(document, "LogFilePath", value => paths.IsEarlier(value) ? null : value);
            Change(document, "PluginFolderPath", WithoutEarlierPluginFolders);
            document.Save(file, SaveOptions.DisableFormatting);
        }

        /// <summary>Converts the copy of the options file of the portable edition, which is in <paramref name="folder"/>.</summary>
        internal static void ConvertPortable(string file, string folder)
        {
            if (Load(file) is not { } document) return;

            foreach (string option in new[] { "ConnectionFilePath", "BackupLocation", "CustomConsPath" })
                Change(document, option, value => BesideTheProgram(value, folder));

            Change(document, "LogFilePath", value =>
                Path.GetFileName(value).Equals(EarlierPaths.DataFolderName + ".log", StringComparison.OrdinalIgnoreCase) ? null : value);
            Change(document, "PluginFolderPath", WithoutEarlierPluginFolders);
            document.Save(file, SaveOptions.DisableFormatting);
        }

        private static XDocument? Load(string file)
        {
            try
            {
                return XDocument.Load(file, LoadOptions.PreserveWhitespace);
            }
            catch (XmlException)
            {
                return null; // Damaged. The upgrade of the settings reports it.
            }
        }

        /// <summary>Sets the option to the result of <paramref name="convert"/>, or removes it if that is null, so that its default applies.</summary>
        private static void Change(XDocument document, string option, Func<string, string?> convert)
        {
            foreach (XElement setting in document.Descendants("setting").Where(setting => (string?)setting.Attribute("name") == option).ToList())
            {
                // user.config has the value in an element, the file of the portable edition does not.
                XElement value = setting.Element("value") ?? setting;
                if (string.IsNullOrWhiteSpace(value.Value)) continue;

                string? converted = convert(value.Value);
                if (converted == null) setting.Remove();
                else if (converted != value.Value) value.Value = converted;
            }
        }

        /// <summary>
        /// The path of a file that was copied to <paramref name="folder"/> together with the options, if it still leads
        /// to the folder of the portable mRemoteNG.
        /// </summary>
        internal static string BesideTheProgram(string path, string folder)
        {
            if (!Path.IsPathFullyQualified(path)) return path;
            string copy = Path.Combine(folder, Path.GetFileName(path));
            bool isInFolderOfTheProgram = File.Exists(Path.Combine(Path.GetDirectoryName(path) ?? "", EarlierPaths.ExecutableName));
            return File.Exists(copy) && (!File.Exists(path) || isInFolderOfTheProgram) ? copy : path;
        }

        /// <summary>
        /// mRemoteNG saves its own Plugins folder as an option. Its plugins do not fit Huherko Remote, and those of
        /// Huherko Remote are in another folder. Network folders stay, because they may be away just now.
        /// </summary>
        private static string? WithoutEarlierPluginFolders(string folders)
        {
            string[] all = folders.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string[] kept = all.Where(folder => folder.StartsWith(@"\\", StringComparison.Ordinal)
                                                || (Directory.Exists(folder) && !HasEarlierProgram(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder))))).ToArray();
            return kept.Length == all.Length ? folders : kept.Length == 0 ? null : string.Join(";", kept);
        }

        private static bool HasEarlierProgram(string? folder) => folder != null && File.Exists(Path.Combine(folder, EarlierPaths.ExecutableName));
    }
}
