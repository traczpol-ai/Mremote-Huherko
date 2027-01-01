using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Import
{
    /// <summary>
    /// Imports a Royal TS / Royal TSX document into a new folder named after the document.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class RoyalTsImporter : IConnectionImporter<string>
    {
        // A .rtsz file is either the document's XML or a zip archive holding it under this name.
        private const string ZippedDocumentName = "Document.rtsz";

        // Far more than a document of thousands of connections with their icons needs
        internal const long MaxDocumentBytes = 100 * 1024 * 1024;

        // The text of a document rarely gets smaller than a fiftieth of its size. Small documents are not checked.
        internal const int MaxCompressionRatio = 200;
        internal const long RatioCheckedFromBytes = 5 * 1024 * 1024;

        public void Import(string fileName, ContainerInfo destinationContainer)
        {
            RoyalTsDocumentDeserializer deserializer = new();
            ConnectionTreeModel connectionTreeModel = deserializer.Deserialize(ReadDocument(fileName));

            foreach ((string objectType, int count) in deserializer.SkippedObjectTypes)
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                    $"Royal TS import: {count} {objectType} object(s) skipped, Huherko Remote has no equivalent.");
            if (deserializer.PasswordsNotImported > 0)
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                    $"Royal TS import: {deserializer.PasswordsNotImported} password(s) not imported. Royal TS stores them encrypted with the document's key.");

            ContainerInfo importContainer = new()
            {
                Name = deserializer.DocumentName.Length > 0 ? deserializer.DocumentName : Path.GetFileNameWithoutExtension(fileName)
            };
            importContainer.AddChildRange(connectionTreeModel.RootNodes[0].Children.ToArray());
            destinationContainer.AddChild(importContainer);
        }

        internal static string ReadDocument(string fileName, long maxBytes = MaxDocumentBytes)
        {
            if (!IsZipArchive(fileName))
            {
                using FileStream file = File.OpenRead(fileName);
                return ReadText(file, fileName, maxBytes, long.MaxValue);
            }

            using ZipArchive archive = ZipFile.OpenRead(fileName);
            ZipArchiveEntry entry = archive.GetEntry(ZippedDocumentName) ?? archive.Entries.FirstOrDefault()
                                    ?? throw new FileFormatException("The Royal TS document archive is empty.");
            // The entry names its own size, so that is only good for the comparison as long as the archive is that large.
            long compressedBytes = Math.Min(entry.CompressedLength, new FileInfo(fileName).Length);
            using Stream document = entry.Open();
            return ReadText(document, fileName, maxBytes, Math.Max(compressedBytes * MaxCompressionRatio, RatioCheckedFromBytes));
        }

        // Counts what is really read: the size an archive states can be wrong.
        private static string ReadText(Stream stream, string fileName, long maxBytes, long maxBytesForRatio)
        {
            using MemoryStream content = new();
            byte[] buffer = new byte[81920];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (content.Length + read > maxBytes)
                    throw new FileFormatException(string.Format(Language.RoyalTsDocumentTooLarge, Path.GetFileName(fileName), maxBytes / (1024 * 1024)));
                if (content.Length + read > maxBytesForRatio)
                    throw new FileFormatException(string.Format(Language.RoyalTsDocumentTooCompressed, Path.GetFileName(fileName), MaxCompressionRatio));
                content.Write(buffer, 0, read);
            }

            content.Position = 0;
            using StreamReader reader = new(content);
            return reader.ReadToEnd();
        }

        private static bool IsZipArchive(string fileName)
        {
            using FileStream stream = File.OpenRead(fileName);
            return stream.ReadByte() == 'P' && stream.ReadByte() == 'K';
        }
    }
}
