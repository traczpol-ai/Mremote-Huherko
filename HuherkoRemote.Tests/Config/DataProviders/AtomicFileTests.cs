using System;
using System.Diagnostics;
using System.IO;
using HuherkoRemote.Config.DataProviders;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.DataProviders;

[TestFixture]
public class AtomicFileTests
{
    [Test]
    public void ReplacesExistingFileAndLeavesNoTemporaryFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(directory, "connections.xml");
            AtomicFile.WriteAllText(path, "first");
            AtomicFile.WriteAllText(path, "second");
            Assert.That(File.ReadAllText(path), Is.EqualTo("second"));
            Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(1));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public void ReplacesExistingFileWithLongNameAndLeavesNoTemporaryFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, new string('a', 219) + ".xml");
        try
        {
            File.WriteAllText(path, "original");
            AtomicFile.WriteAllText(path, "replacement");
            Assert.That(File.ReadAllText(path), Is.EqualTo("replacement"));
            Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(1));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    [Platform("Win")]
    public void FailedReplacementPreservesExistingFileAndCleansTemporaryFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, "connections.xml");
        File.WriteAllText(destination, "original");
        try
        {
            using (var stream = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.That(() => AtomicFile.WriteAllText(destination, "replacement"), Throws.InstanceOf<IOException>());
                using (var reader = new StreamReader(stream))
                    Assert.That(reader.ReadToEnd(), Is.EqualTo("original"));
                Assert.That(Directory.GetFiles(directory), Is.EquivalentTo(new[] { destination }));
            }
            Assert.That(File.ReadAllText(destination), Is.EqualTo("original"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public void FailedMovePreservesExistingDirectoryAndCleansTemporaryFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, "occupied");
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "original"), "keep");
        try
        {
            Assert.That(() => AtomicFile.WriteAllText(destination, "replacement"), Throws.InstanceOf<IOException>());
            Assert.That(File.ReadAllText(Path.Combine(destination, "original")), Is.EqualTo("keep"));
            Assert.That(Directory.GetFiles(directory), Is.Empty);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // 20 MB are about 10,000 connections. Waiting for the disk after every 4 KB took 15 seconds or more. The limit depends on
    // the disk at that moment, because the one of a shared test machine can be busy: the best of three attempts of each kind.
    [Test]
    public void ALargeFileIsWrittenWithoutWaitingForEveryBlock()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string content = new('x', 20 * 1024 * 1024);
        byte[] bytes = new byte[content.Length];
        TimeSpan inOnePiece = TimeSpan.MaxValue;
        TimeSpan atomic = TimeSpan.MaxValue;
        try
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                TimeSpan plain = Time(() =>
                {
                    using FileStream stream = new(path, FileMode.Create, FileAccess.Write);
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                });
                TimeSpan replaced = Time(() => AtomicFile.WriteAllText(path, content));
                Assert.That(new FileInfo(path).Length, Is.EqualTo(content.Length));
                if (plain < inOnePiece) inOnePiece = plain;
                if (replaced < atomic) atomic = replaced;
            }

            TestContext.Out.WriteLine($"In one piece: {inOnePiece}, atomic: {atomic}");
            Assert.That(atomic, Is.LessThan(inOnePiece * 3 + TimeSpan.FromSeconds(3)));
        }
        finally { File.Delete(path); }
    }

    private static TimeSpan Time(Action action)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        action();
        return elapsed.Elapsed;
    }
}
