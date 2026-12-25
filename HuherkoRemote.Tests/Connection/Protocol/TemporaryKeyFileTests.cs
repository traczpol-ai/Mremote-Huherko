using System;
using System.IO;
using HuherkoRemote.Connection.Protocol;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

/// <summary>A private key that a crash left in the temporary folder is deleted at the next start.</summary>
public class TemporaryKeyFileTests
{
    private const string Key = "PuTTY-User-Key-File-2: ssh-rsa\r\nmade-up";

    private string _folder;

    [SetUp]
    public void SetUp() => _folder = Directory.CreateTempSubdirectory("huherko keys ").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    [Test]
    public void TheKeyIsWrittenIntoItsOwnFolder()
    {
        string folder = Path.Combine(_folder, "new");

        string file = TemporaryKeyFile.Write(folder, Key), second = TemporaryKeyFile.Write(folder, Key);

        Assert.That(Path.GetDirectoryName(file), Is.EqualTo(folder));
        Assert.That(second, Is.Not.EqualTo(file));
        Assert.That(File.ReadAllText(file), Is.EqualTo(Key));
        Assert.That(TemporaryKeyFile.Folder, Does.StartWith(Path.GetTempPath()));
    }

    [Test]
    public void OnlyFilesOfARunningInstanceAreKept()
    {
        string own = TemporaryKeyFile.Write(_folder, Key);
        File.WriteAllText(Path.Combine(_folder, "4711-ended.ppk"), Key);
        File.WriteAllText(Path.Combine(_folder, "other.ppk"), Key);

        TemporaryKeyFile.DeleteLeftovers(_folder, (process, _) => process == Environment.ProcessId);
        Assert.That(Directory.GetFiles(_folder), Is.EqualTo(new[] { own }));

        TemporaryKeyFile.DeleteLeftovers(_folder, (_, _) => false);
        Assert.That(Directory.GetFiles(_folder), Is.Empty);
        Assert.That(() => TemporaryKeyFile.DeleteLeftovers(Path.Combine(_folder, "missing"), (_, _) => false), Throws.Nothing);
    }

    [Test]
    public void TheStartKeepsAKeyThatIsInUseNow()
    {
        string own = TemporaryKeyFile.Write(Key);
        string ended = Path.Combine(TemporaryKeyFile.Folder, $"{int.MaxValue}-{Guid.NewGuid():N}.ppk");
        // Older than this process, which has got the number of the one that wrote it
        string reused = Path.Combine(TemporaryKeyFile.Folder, $"{Environment.ProcessId}-{Guid.NewGuid():N}.ppk");
        File.WriteAllText(ended, Key);
        File.WriteAllText(reused, Key);
        File.SetCreationTimeUtc(reused, DateTime.UtcNow.AddDays(-2));
        try
        {
            TemporaryKeyFile.DeleteLeftovers();

            Assert.That(own, Does.Exist);
            Assert.That(ended, Does.Not.Exist);
            Assert.That(reused, Does.Not.Exist);
        }
        finally
        {
            File.Delete(own);
        }
    }

    [Test]
    public void OfTheFilesInTheTemporaryFolderOnlyThoseOfEarlierVersionsAreDeleted()
    {
        Create("abcd1234.x5z.ppk", Key);
        string[] kept =
        [
            Create("recent12.x5z.ppk", Key, age: TimeSpan.Zero),
            Create("ordinary.abc.ppk", Key, attributes: FileAttributes.Normal),
            Create("noputty1.abc.ppk", "something else"),
            Create("my key.ppk", Key),
            Create("abcd1234.x5z.txt", Key),
        ];

        TemporaryKeyFile.DeleteEarlierLeftovers(_folder);

        Assert.That(Directory.GetFiles(_folder), Is.EquivalentTo(kept));
    }

    private string Create(string name, string text, TimeSpan? age = null, FileAttributes attributes = FileAttributes.Temporary)
    {
        string file = Path.Combine(_folder, name);
        File.WriteAllText(file, text);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow - (age ?? TimeSpan.FromDays(3)));
        File.SetAttributes(file, attributes);
        return file;
    }
}
