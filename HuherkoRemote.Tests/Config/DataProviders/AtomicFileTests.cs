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

    // 20 MB are about 10,000 connections. Waiting for the disk after every 4 KB took 15 seconds or more.
    [Test]
    public void ALargeFileIsWrittenWithoutWaitingForEveryBlock()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string content = new('x', 20 * 1024 * 1024);
        try
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            AtomicFile.WriteAllText(path, content);
            elapsed.Stop();

            Assert.That(new FileInfo(path).Length, Is.EqualTo(content.Length));
            Assert.That(elapsed.Elapsed, Is.LessThan(TimeSpan.FromSeconds(7)));
        }
        finally { File.Delete(path); }
    }
}
