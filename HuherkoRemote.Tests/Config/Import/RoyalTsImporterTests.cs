using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using HuherkoRemote.App;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Tests.Config.Serializers.MiscSerializers;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Import;

public class RoyalTsImporterTests
{
    private const string MinimalDocument =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <RTSZDocument>
          <RoyalSSHConnection>
            <ID>b0000000-0000-4000-8000-000000000001</ID>
            <ParentID>b0000000-0000-4000-8000-000000000000</ParentID>
            <Name>router</Name>
            <URI>10.0.0.1</URI>
            <PositionNr>2</PositionNr>
          </RoyalSSHConnection>
        </RTSZDocument>
        """;

    private static readonly Encoding Utf8WithBom = new UTF8Encoding(true);

    [Test]
    public void PlainXmlDocumentIsImportedIntoAFolderNamedAfterTheDocument()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            File.WriteAllText(file, RoyalTsDocumentDeserializerTests.Document, Utf8WithBom);
            var destination = new ContainerInfo();

            new RoyalTsImporter().Import(file, destination);

            var imported = (ContainerInfo)destination.Children.Single();
            Assert.That(imported.Name, Is.EqualTo("Lab"));
            Assert.That(imported.Children.Select(node => node.Name), Is.EqualTo(new[] { "Web", "Servers" }));
        }
    }

    [Test]
    public void ZippedDocumentIsReadFromTheArchive()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            using (var stream = File.Create(file))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("Document.rtsz").Open(), Utf8WithBom))
                writer.Write(RoyalTsDocumentDeserializerTests.Document);
            var destination = new ContainerInfo();

            new RoyalTsImporter().Import(file, destination);

            var imported = (ContainerInfo)destination.Children.Single();
            Assert.That(imported.Name, Is.EqualTo("Lab"));
            Assert.That(imported.GetRecursiveChildList().Any(node => node.Name == "dc01"), Is.True);
        }
    }

    [Test]
    public void DocumentLargerThanTheLimitIsRefused([Values] bool zipped)
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            string document = new('x', 3 * 1024 * 1024);
            if (zipped)
                WriteArchive(file, document.Length, CompressionLevel.NoCompression);
            else
                File.WriteAllText(file, document);

            Assert.That(() => RoyalTsImporter.ReadDocument(file, 2 * 1024 * 1024),
                        Throws.TypeOf<FileFormatException>().With.Message.Contains(Path.GetFileName(file)).And.Message.Contains("2 MB"));
            Assert.That(RoyalTsImporter.ReadDocument(file, 3 * 1024 * 1024), Has.Length.EqualTo(document.Length));
        }
    }

    [Test]
    public void DocumentCompressedFarMoreThanTextCanBeIsRefusedAndTheUserIsTold()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            WriteArchive(file, 20 * 1024 * 1024, CompressionLevel.Optimal);
            Assert.That(new FileInfo(file).Length, Is.LessThan(100 * 1024));
            var destination = new ContainerInfo();
            var failed = false;

            HuherkoRemote.App.Import.HeadlessFileImport(new[] { file }, destination, new ConnectionsService(PuttySessionsManager.Instance),
                                                        _ => failed = true);

            Assert.That(failed, Is.True);
            Assert.That(destination.Children, Is.Empty);
            IMessage message = Runtime.MessageCollector.Messages.Single(m => m.Text.Contains(Path.GetFileName(file)));
            Assert.That(message.OnlyLog, Is.False);
            Assert.That(message.Text, Does.Contain($"{RoyalTsImporter.MaxCompressionRatio}"));
        }
    }

    [Test]
    public void SmallDocumentMayBeCompressedWell()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            WriteArchive(file, 1024 * 1024, CompressionLevel.Optimal);

            Assert.That(RoyalTsImporter.ReadDocument(file), Has.Length.EqualTo(1024 * 1024));
        }
    }

    private static void WriteArchive(string file, int length, CompressionLevel compression)
    {
        using var stream = File.Create(file);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        using var entry = archive.CreateEntry("Document.rtsz", compression).Open();
        entry.Write(Enumerable.Repeat((byte)'x', length).ToArray());
    }

    [Test]
    public void DocumentWithoutANameIsImportedUnderTheFileName()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            File.WriteAllText(file, MinimalDocument, Utf8WithBom);
            var destination = new ContainerInfo();

            new RoyalTsImporter().Import(file, destination);

            var imported = (ContainerInfo)destination.Children.Single();
            Assert.That(imported.Name, Is.EqualTo(Path.GetFileNameWithoutExtension(file)));
            Assert.That(imported.Children.Single().Name, Is.EqualTo("router"));
        }
    }

    [Test]
    public void ImportFromFileRecognisesTheRtszExtension()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".rtsz"))
        {
            File.WriteAllText(file, MinimalDocument, Utf8WithBom);
            var conService = new ConnectionsService(PuttySessionsManager.Instance);
            var destination = new ContainerInfo();
            var failed = false;

            // Import alone would name this test namespace, not HuherkoRemote.App.Import.
            HuherkoRemote.App.Import.HeadlessFileImport(new[] { file }, destination, conService, _ => failed = true);

            Assert.That(failed, Is.False);
            Assert.That(destination.Children, Has.One.Items);
        }
    }
}
