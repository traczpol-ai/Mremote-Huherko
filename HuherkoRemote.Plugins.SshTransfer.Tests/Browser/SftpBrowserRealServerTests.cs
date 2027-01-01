using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Browser;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Browser;

/// <summary>
/// The file browser with a real test server, which is set as for <see cref="SftpRealServerTests"/>. Each test works
/// in a new folder and deletes it again.
/// </summary>
[TestFixture]
[Category("RealSftp")]
public class SftpBrowserRealServerTests
{
    private static readonly BrowserTexts Texts = new((_, fallback) => fallback);

    private SftpClient _client;
    private SshNetRemoteFiles _files;
    private TemporaryDirectory _temp;
    private string _folder;

    private static string Setting(string name) => Environment.GetEnvironmentVariable("HUHERKO_SFTP_" + name);

    [SetUp]
    public void SetUp()
    {
        string host = Setting("HOST");
        string user = Setting("USER");
        string password = Setting("PASSWORD");
        string directory = Setting("DIR");
        int port = int.TryParse(Setting("PORT"), out int number) ? number : 22;
        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(directory))
        {
            Assert.Ignore("No test server: set HUHERKO_SFTP_HOST, HUHERKO_SFTP_USER, HUHERKO_SFTP_PASSWORD and HUHERKO_SFTP_DIR.");
        }

        HostEndpoint endpoint = TestData.Endpoint(host, port);
        HostKeyConnector connector = new(new MemoryHostKeyStore(), new RecordingPrompt(HostKeyDecision.Trust), _ => { });
        _client = connector.Connect(endpoint, () => SecureTransferService.CreateSftpClient(endpoint, user, password));
        _files = new SshNetRemoteFiles(_client, message => TestContext.Progress.WriteLine(message));
        _temp = new TemporaryDirectory();
        RemoteListing start = _files.List(directory, CancellationToken.None);
        string name = "browser-" + Guid.NewGuid().ToString("N");
        Change().CreateFolder(start.Path, name);
        _folder = RemotePath.Combine(start.Path, name);
        TestContext.Progress.WriteLine("Remote folder: " + _folder);
    }

    [TearDown]
    public void TearDown()
    {
        if (_files is { IsConnected: true } && _folder is not null)
        {
            string parent = RemotePath.Parent(_folder);
            OperationReport report = Change().Delete(parent, _files.List(parent, CancellationToken.None).Entries.Where(entry => entry.FullPath == _folder).ToList());
            Assert.That(report.Failures, Is.Empty);
        }

        _files?.Dispose();
        _temp?.Dispose();
    }

    private static OverwriteChoice Answer(OverwriteAnswer answer) => new((_, _) => answer);

    private ChangeJob Change() => new(_files, Texts, new OperationProgress(), CancellationToken.None);

    private OperationReport Upload(params string[] paths) =>
        new UploadJob(_files, Texts, Answer(OverwriteAnswer.Overwrite), new OperationProgress(), CancellationToken.None).Run(paths, _folder);

    private OperationReport Download(string name, OverwriteAnswer answer, CancellationToken cancellationToken, OperationProgress progress = null)
    {
        string target = _temp.File("downloaded");
        Directory.CreateDirectory(target);
        return new DownloadJob(_files, Texts, Answer(answer), progress ?? new OperationProgress(), cancellationToken).Run([Entry(name)], target);
    }

    private RemoteEntry Entry(string name) => _files.List(_folder, CancellationToken.None).Entries.Single(entry => entry.Name == name);

    private string LocalFile(string name, int length)
    {
        string path = _temp.File(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(length));
        return path;
    }

    [Test]
    public void AFolderGoesToTheServerAndBack()
    {
        string first = LocalFile("data/pierwszy plik.bin", 3_000_000);
        string second = LocalFile("data/inner/second.bin", 70_000);
        string empty = LocalFile("data/inner/empty", 0);

        OperationReport up = Upload(_temp.File("data"));
        OperationReport down = Download("data", OverwriteAnswer.Cancel, CancellationToken.None);

        Assert.That(up.Failures.Concat(down.Failures), Is.Empty);
        Assert.That((up.Done, down.Done), Is.EqualTo((3, 3)));
        foreach (string file in new[] { first, second, empty })
        {
            string copy = Path.Combine(_temp.Path, "downloaded", Path.GetRelativePath(_temp.Path, file));
            Assert.That(File.ReadAllBytes(copy), Is.EqualTo(File.ReadAllBytes(file)), file);
        }

        RemoteEntry data = Entry("data");
        Assert.That(data.Kind, Is.EqualTo(RemoteKind.Directory));
        RemoteEntry remote = _files.List(data.FullPath, CancellationToken.None).Entries.Single(entry => entry.Kind == RemoteKind.File);
        Assert.That(remote.Size, Is.EqualTo(3_000_000));
        Assert.That(remote.Modified, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(10)));
    }

    [Test]
    public void AnEntryIsRenamedAndAnotherOneIsNotReplaced()
    {
        Upload(LocalFile("one", 10), LocalFile("two", 20));

        Change().Rename(_folder, Entry("one"), "three");

        Assert.Throws<IOException>(() => Change().Rename(_folder, Entry("three"), "two"));
        Assert.That(_files.List(_folder, CancellationToken.None).Entries.Select(entry => (entry.Name, entry.Size)).Order(), Is.EqualTo(new[] { ("three", 10L), ("two", 20L) }));
    }

    [Test]
    public void ACancelledDownloadKeepsTheExistingFileAndTheConnection()
    {
        Upload(LocalFile("large", 20_000_000));
        string existing = LocalFile("downloaded/large", 100);
        byte[] before = File.ReadAllBytes(existing);
        using CancellationTokenSource cancellation = new();
        OperationProgress progress = new();
        using Timer timer = new(
            _ =>
            {
                if (progress.Percent > 0)
                {
                    cancellation.Cancel();
                }
            },
            null,
            0,
            1);

        Assert.That(() => Download("large", OverwriteAnswer.Overwrite, cancellation.Token, progress), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(File.ReadAllBytes(existing), Is.EqualTo(before));
        Assert.That(Directory.GetFiles(Path.GetDirectoryName(existing)), Has.Length.EqualTo(1));
        Assert.That(Entry("large").Size, Is.EqualTo(20_000_000));
    }

    // The library would delete and rename what the link leads to.
    [Test]
    public void OfALinkOnlyTheLinkIsRenamedAndDeleted()
    {
        LocalFile("keep/file", 10);
        Upload(_temp.File("keep"));
        string target = Entry("keep").FullPath;
        CreateLink("link", "keep", target);
        RemoteEntry link = Entry("link");
        Assert.That(link.Kind, Is.EqualTo(RemoteKind.Link));

        Change().Rename(_folder, link, "renamed");
        Assert.That(_files.List(_folder, CancellationToken.None).Entries.Select(entry => entry.Name).Order(), Is.EqualTo(new[] { "keep", "renamed" }));

        OperationReport report = Change().Delete(_folder, [Entry("renamed")]);

        Assert.That(report.Failures, Is.Empty);
        Assert.That(_files.List(_folder, CancellationToken.None).Entries.Single().Name, Is.EqualTo("keep"));
        Assert.That(_files.List(target, CancellationToken.None).Entries.Single().Size, Is.EqualTo(10));
    }

    private void CreateLink(string name, string targetName, string target)
    {
        // The test account may not make links on Windows, but the account that runs the tests may.
        string path = _folder.TrimStart('/').Replace('/', '\\');
        if (Path.IsPathFullyQualified(path) && Directory.Exists(path))
        {
            Directory.CreateSymbolicLink(Path.Combine(path, name), Path.Combine(path, targetName));
            return;
        }

        _client.SymbolicLink(target, RemotePath.Combine(_folder, name));
    }
}
