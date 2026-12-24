using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
public class KnownHostsFileStoreTests
{
    private TemporaryDirectory _directory;
    private string _path;
    private KnownHostsFileStore _store;
    private HostEndpoint _server;
    private HostPublicKey _first;
    private HostPublicKey _second;

    [SetUp]
    public void SetUp()
    {
        _directory = new TemporaryDirectory();
        _path = _directory.File(KnownHostsFileStore.DefaultFileName);
        _store = new KnownHostsFileStore(_path);
        _server = TestData.Endpoint("server.example.com");
        _first = TestData.Key(TestData.Ed25519Blob(1));
        _second = TestData.Key(TestData.Ed25519Blob(2));
    }

    [TearDown]
    public void TearDown() => _directory.Dispose();

    [Test]
    public void MissingFileMeansUnknownServerAndReadingCreatesNothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_store.Find(_server), Is.Null);
            Assert.That(Directory.GetFileSystemEntries(_directory.Path), Is.Empty);
        });
    }

    [Test]
    public void MissingDirectoryIsCreatedOnTheFirstSave()
    {
        KnownHostsFileStore store = new(Path.Combine(_directory.Path, "settings", KnownHostsFileStore.DefaultFileName));

        Assert.That(store.Find(_server), Is.Null);
        store.Add(_server, _first);

        Assert.That(store.Find(_server), Is.EqualTo(_first));
    }

    [Test]
    public void SavedKeyIsReadByAnotherInstance()
    {
        _store.Add(_server, _first);

        Assert.That(new KnownHostsFileStore(_path).Find(_server), Is.EqualTo(_first));
    }

    [Test]
    public void FileHoldsTheHeaderAndOnePublicKeyPerLine()
    {
        _store.Add(_server, _first);
        _store.Add(TestData.Endpoint("server.example.com", 2222), _second);

        Assert.That(File.ReadAllLines(_path), Is.EqualTo(new[]
        {
            KnownHostsFileStore.Header,
            "server.example.com ssh-ed25519 " + _first.ToBase64(),
            "[server.example.com]:2222 ssh-ed25519 " + _second.ToBase64(),
        }));
    }

    [Test]
    public void KeyIsBoundToHostAndPort()
    {
        _store.Add(TestData.Endpoint("server.example.com", 2222), _first);

        Assert.Multiple(() =>
        {
            Assert.That(_store.Find(_server), Is.Null);
            Assert.That(_store.Find(TestData.Endpoint("server.example.com", 2223)), Is.Null);
            Assert.That(_store.Find(TestData.Endpoint("other.example.com", 2222)), Is.Null);
            Assert.That(_store.Find(TestData.Endpoint("SERVER.example.com.", 2222)), Is.EqualTo(_first));
        });
    }

    [Test]
    public void IPv6EntriesAreRead()
    {
        _store.Add(TestData.Endpoint("2001:db8::1"), _first);
        _store.Add(TestData.Endpoint("2001:db8::1", 2222), _second);

        Assert.Multiple(() =>
        {
            Assert.That(_store.Find(TestData.Endpoint("[2001:DB8::1]")), Is.EqualTo(_first));
            Assert.That(_store.Find(TestData.Endpoint("2001:db8::1", 2222)), Is.EqualTo(_second));
        });
    }

    [Test]
    public void SavingTheSameKeyAgainChangesNothing()
    {
        _store.Add(_server, _first);
        byte[] before = File.ReadAllBytes(_path);

        _store.Add(_server, _first);

        Assert.That(File.ReadAllBytes(_path), Is.EqualTo(before));
    }

    [Test]
    public void AddNeverOverwritesAnotherKey()
    {
        _store.Add(_server, _first);
        byte[] before = File.ReadAllBytes(_path);

        HostKeyStoreException error = Assert.Throws<HostKeyStoreException>(() => _store.Add(_server, _second));

        Assert.Multiple(() =>
        {
            Assert.That(error.Error, Is.EqualTo(HostKeyStoreError.Conflict));
            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(before));
        });
    }

    [Test]
    public void ReplaceNeedsTheExpectedKey()
    {
        _store.Add(_server, _first);
        byte[] before = File.ReadAllBytes(_path);
        HostPublicKey third = TestData.Key(TestData.Ed25519Blob(3));

        HostKeyStoreException error = Assert.Throws<HostKeyStoreException>(() => _store.Replace(_server, _second, third));

        Assert.Multiple(() =>
        {
            Assert.That(error.Error, Is.EqualTo(HostKeyStoreError.Conflict));
            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(before));
        });
    }

    [Test]
    public void ReplaceKeepsCommentsAndOtherServers()
    {
        HostEndpoint other = TestData.Endpoint("other.example.com");
        File.WriteAllText(_path, string.Join("\n",
            KnownHostsFileStore.Header,
            "# added by the administrator",
            "server.example.com ssh-ed25519 " + _first.ToBase64(),
            "other.example.com ssh-ed25519 " + _first.ToBase64()) + "\n");

        _store.Replace(_server, _first, _second);

        Assert.Multiple(() =>
        {
            Assert.That(_store.Find(_server), Is.EqualTo(_second));
            Assert.That(_store.Find(other), Is.EqualTo(_first));
            Assert.That(File.ReadAllText(_path), Does.Contain("# added by the administrator"));
            Assert.That(File.ReadAllLines(_path), Has.Length.EqualTo(4));
        });
    }

    [Test]
    public void EditorVariationsAreAccepted()
    {
        string content = "\r\n" + KnownHostsFileStore.Header + "\r\n\r\n  SERVER.Example.COM\tssh-ed25519   " + _first.ToBase64() + "  \r\n";
        File.WriteAllText(_path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.That(_store.Find(_server), Is.EqualTo(_first));
    }

    [Test]
    public void IdenticalDuplicateEntriesAreAccepted()
    {
        string entry = "server.example.com ssh-ed25519 " + _first.ToBase64();
        File.WriteAllText(_path, $"{KnownHostsFileStore.Header}\n{entry}\n{entry}\n");

        Assert.That(_store.Find(_server), Is.EqualTo(_first));

        _store.Replace(_server, _first, _second);

        Assert.That(File.ReadAllLines(_path), Has.Length.EqualTo(2));
    }

    [Test]
    public void ContradictingDuplicateEntriesDamageTheFile()
    {
        File.WriteAllText(_path,
            $"{KnownHostsFileStore.Header}\nserver.example.com ssh-ed25519 {_first.ToBase64()}\nSERVER.example.com. ssh-ed25519 {_second.ToBase64()}\n");

        AssertDamaged();
    }

    [TestCase("")]
    [TestCase("server.example.com ssh-ed25519 {key}\n")]
    [TestCase("# mRemoteNG SshTransfer known hosts, format 2\n")]
    [TestCase("{header}\ngarbage\n")]
    [TestCase("{header}\nserver.example.com ssh-ed25519\n")]
    [TestCase("{header}\nserver.example.com ssh-ed25519 not-base64!\n")]
    [TestCase("{header}\nserver.example.com ssh-ed25519 AAAA\n")]
    [TestCase("{header}\nserver.example.com ssh-rsa {key}\n")]
    [TestCase("{header}\nserver.example.com ssh-ed25519 {key} comment\n")]
    [TestCase("{header}\n@cert-authority server.example.com ssh-ed25519 {key}\n")]
    [TestCase("{header}\n*.example.com ssh-ed25519 {key}\n")]
    [TestCase("{header}\nserver.example.com,192.0.2.1 ssh-ed25519 {key}\n")]
    [TestCase("{header}\n|1|c2FsdA==|aGFzaA== ssh-ed25519 {key}\n")]
    public void DamagedFileIsNeitherUsedNorOverwritten(string content)
    {
        File.WriteAllText(_path, content.Replace("{header}", KnownHostsFileStore.Header).Replace("{key}", _first.ToBase64()));

        AssertDamaged();
    }

    [Test]
    public void InvalidUtf8DamagesTheFile()
    {
        File.WriteAllBytes(_path, new byte[] { 0xC3, 0x28, 0x0A });

        AssertDamaged();
    }

    [Test]
    public void VeryLargeFileIsRejected()
    {
        File.WriteAllText(_path, KnownHostsFileStore.Header + "\n" + new string('#', 2 * 1024 * 1024));

        AssertDamaged();
    }

    [Test]
    public void UnreadableFileIsAnErrorAndNotAnUnknownServer()
    {
        Directory.CreateDirectory(_path);

        HostKeyStoreException error = Assert.Throws<HostKeyStoreException>(() => _store.Find(_server));

        Assert.Multiple(() =>
        {
            Assert.That(error.Error, Is.EqualTo(HostKeyStoreError.Unavailable));
            Assert.Throws<HostKeyStoreException>(() => _store.Add(_server, _first));
        });
    }

    [Test]
    public void LockedFileIsAnError()
    {
        _store.Add(_server, _first);
        using FileStream held = new(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        HostKeyStoreException error = Assert.Throws<HostKeyStoreException>(() => _store.Find(_server));

        Assert.That(error.Error, Is.EqualTo(HostKeyStoreError.Unavailable));
    }

    [Test]
    public void ImpossibleLocationIsAWriteError()
    {
        string file = _directory.File("a-file");
        File.WriteAllText(file, "x");
        KnownHostsFileStore store = new(Path.Combine(file, KnownHostsFileStore.DefaultFileName));

        HostKeyStoreException error = Assert.Throws<HostKeyStoreException>(() => store.Add(_server, _first));

        Assert.That(error.Error, Is.EqualTo(HostKeyStoreError.WriteFailed));
    }

    [Test]
    public void ReadOnlyFileIsAWriteErrorAndStaysUnchanged()
    {
        _store.Add(_server, _first);
        byte[] before = File.ReadAllBytes(_path);
        File.SetAttributes(_path, FileAttributes.ReadOnly);

        HostKeyStoreException error = Assert.Throws<HostKeyStoreException>(() => _store.Replace(_server, _first, _second));

        Assert.Multiple(() =>
        {
            Assert.That(error.Error, Is.EqualTo(HostKeyStoreError.WriteFailed));
            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(before));
            Assert.That(Directory.GetFiles(_directory.Path, "*.tmp"), Is.Empty);
        });
    }

    [Test]
    public void NoTemporaryFileRemains()
    {
        _store.Add(_server, _first);
        _store.Replace(_server, _first, _second);

        Assert.That(Directory.GetFiles(_directory.Path, "*.tmp"), Is.Empty);
    }

    [Test]
    public void ParallelSavesOfOneKeyGiveOneEntry()
    {
        Parallel.For(0, 8, _ => new KnownHostsFileStore(_path).Add(_server, _first));

        Assert.That(File.ReadAllLines(_path), Has.Length.EqualTo(2));
    }

    [Test]
    public void ParallelSavesOfDifferentServersAreAllKept()
    {
        Parallel.For(0, 8, i => new KnownHostsFileStore(_path).Add(TestData.Endpoint("host", 1000 + i), _first));

        Assert.That(File.ReadAllLines(_path), Has.Length.EqualTo(9));
    }

    [Test]
    public void ParallelSavesOfDifferentKeysKeepExactlyOne()
    {
        int saved = 0;

        Parallel.For(0, 8, i =>
        {
            try
            {
                new KnownHostsFileStore(_path).Add(_server, TestData.Key(TestData.Ed25519Blob((byte)i)));
                System.Threading.Interlocked.Increment(ref saved);
            }
            catch (HostKeyStoreException ex) when (ex.Error == HostKeyStoreError.Conflict)
            {
                // Another key was saved first.
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.EqualTo(1));
            Assert.That(File.ReadAllLines(_path).Count(line => line.StartsWith("server.", StringComparison.Ordinal)), Is.EqualTo(1));
        });
    }

    private void AssertDamaged()
    {
        byte[] before = File.ReadAllBytes(_path);

        HostKeyStoreException read = Assert.Throws<HostKeyStoreException>(() => _store.Find(_server));
        HostKeyStoreException write = Assert.Throws<HostKeyStoreException>(() => _store.Add(_server, _first));

        Assert.Multiple(() =>
        {
            Assert.That(read.Error, Is.EqualTo(HostKeyStoreError.Corrupted));
            Assert.That(write.Error, Is.EqualTo(HostKeyStoreError.Corrupted));
            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(before));
        });
    }
}
