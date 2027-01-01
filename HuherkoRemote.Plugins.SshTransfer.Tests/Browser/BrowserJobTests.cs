using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Browser;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Browser;

/// <summary>Downloads, uploads and changes with a server in memory and real local files.</summary>
[TestFixture]
public class BrowserJobTests
{
    private static readonly BrowserTexts Texts = new((_, fallback) => fallback);

    private TemporaryDirectory _temp;
    private string _local;
    private FakeRemoteFiles _remote;
    private FakeBrowserPrompts _prompts;
    private CancellationTokenSource _cancellation;
    private OperationProgress _progress;

    [SetUp]
    public void SetUp()
    {
        _temp = new TemporaryDirectory();
        _local = _temp.File("chosen");
        Directory.CreateDirectory(_local);
        _remote = new FakeRemoteFiles();
        _prompts = new FakeBrowserPrompts();
        _cancellation = new CancellationTokenSource();
        _progress = new OperationProgress();
    }

    [TearDown]
    public void TearDown()
    {
        _cancellation.Dispose();
        foreach (string folder in Directory.GetDirectories(_temp.Path, "*", SearchOption.AllDirectories))
        {
            if (new DirectoryInfo(folder) is { Exists: true, LinkTarget: not null })
            {
                Directory.Delete(folder);
            }
        }

        _temp.Dispose();
    }

    private OperationReport Download(params RemoteEntry[] entries) =>
        new DownloadJob(_remote, Texts, new OverwriteChoice(_prompts.AskOverwrite), _progress, _cancellation.Token).Run(entries, _local);

    private OperationReport Upload(string remoteFolder, params string[] paths) =>
        new UploadJob(_remote, Texts, new OverwriteChoice(_prompts.AskOverwrite), _progress, _cancellation.Token).Run(paths, remoteFolder);

    private ChangeJob Change() => new(_remote, Texts, _progress, _cancellation.Token);

    private string Local(params string[] parts) => Path.Combine([_local, .. parts]);

    private string LocalFile(string content, params string[] parts)
    {
        string path = Local(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>Everything below the temporary folder, so that a file outside of the chosen folder is noticed.</summary>
    private string[] LocalPaths() => Directory.GetFileSystemEntries(_temp.Path, "*", SearchOption.AllDirectories)
        .Select(path => Path.GetRelativePath(_temp.Path, path).Replace('\\', '/')).Where(path => path != "chosen").Order(StringComparer.Ordinal).ToArray();

    [Test]
    public void AFolderIsDownloadedWithEverythingInIt()
    {
        _remote.Folder("/data").File("/data/a.txt", "first").Folder("/data/inner").File("/data/inner/b.txt", "second").Folder("/data/empty");

        OperationReport report = Download(_remote.Entry("/data"));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/data", "chosen/data/a.txt", "chosen/data/empty", "chosen/data/inner", "chosen/data/inner/b.txt" }));
        Assert.That(File.ReadAllText(Local("data", "inner", "b.txt")), Is.EqualTo("second"));
        Assert.That(File.GetLastWriteTimeUtc(Local("data", "a.txt")), Is.EqualTo(FakeRemoteFiles.Modified));
        Assert.That(report.Done, Is.EqualTo(2));
        Assert.That(report.Failed, Is.Zero);
        Assert.That(_progress.Percent, Is.EqualTo(99));
    }

    [TestCase("..")]
    [TestCase("..\\evil.txt")]
    [TestCase("C:\\evil.txt")]
    [TestCase("good.txt:stream")]
    [TestCase("NUL")]
    [TestCase("good.txt.")]
    public void ANameThatIsNotSafeIsLeftOutAndTheOthersAreDownloaded(string name)
    {
        _remote.Folder("/data").File("/data/good.txt");
        _remote.Invented["/data"] = [FakeRemoteFiles.Invent("/data", name), FakeRemoteFiles.Invent("/data", name, RemoteKind.Directory)];

        OperationReport report = Download(_remote.Entry("/data"));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/data", "chosen/data/good.txt" }));
        Assert.That(report.Done, Is.EqualTo(1));
        Assert.That(report.Failed, Is.EqualTo(2));
        Assert.That(_remote.Calls, Is.EqualTo(new[] { "download /data/good.txt" }));
    }

    [Test]
    public void NamesThatAreTheSameHereDoNotReplaceEachOther()
    {
        _remote.Folder("/data").File("/data/README", "upper").File("/data/readme", "lower");

        OperationReport report = Download(_remote.Entry("/data"));

        Assert.That(report.Done, Is.EqualTo(1));
        Assert.That(report.Failures.Single(), Does.StartWith("/data/readme: "));
        Assert.That(File.ReadAllText(Local("data", "README")), Is.EqualTo("upper"));
    }

    [Test]
    public void ALinkInsideAFolderIsNotFollowed()
    {
        _remote.Folder("/secret").File("/secret/key").Folder("/data").Link("/data/folder", "/secret").Link("/data/file", "/secret/key").Pipe("/data/pipe");

        OperationReport report = Download(_remote.Entry("/data"));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/data" }));
        Assert.That(report.Failed, Is.EqualTo(3));
        Assert.That(_remote.Calls, Is.Empty);
    }

    [Test]
    public void AFolderThatBecameALinkIsNotFollowed()
    {
        _remote.Folder("/secret").File("/secret/key").Folder("/data");
        RemoteEntry seen = _remote.Entry("/data");
        _remote.Remove("/data");
        _remote.Link("/data", "/secret");

        OperationReport report = Download(seen);

        Assert.That(report.Failed, Is.EqualTo(1));
        Assert.That(_remote.Calls, Is.Empty);
    }

    [Test]
    public void ALinkThatWasPickedIsDownloadedAsTheFileItLeadsTo()
    {
        _remote.File("/log-2026", "newest").Link("/latest", "/log-2026");

        OperationReport report = Download(_remote.Entry("/latest"));

        Assert.That(report.Failed, Is.Zero);
        Assert.That(File.ReadAllText(Local("latest")), Is.EqualTo("newest"));
    }

    [Test]
    public void FoldersWithoutAnEndAreGivenUp()
    {
        string path = "/d";
        _remote.Folder(path);
        for (int i = 0; i < 150; i++)
        {
            path += "/d";
            _remote.Folder(path);
        }

        OperationReport report = Download(_remote.Entry("/d"));

        Assert.That(report.Failures.Single(), Does.EndWith(Texts.TooDeep));
    }

    [TestCase(nameof(OverwriteAnswer.Skip), "old", 0, 1)]
    [TestCase(nameof(OverwriteAnswer.Overwrite), "new", 1, 0)]
    public void AnExistingFileIsReplacedOnlyIfTheUserWantsIt(string answer, string expected, int done, int skipped)
    {
        string path = LocalFile("old", "a.txt");
        _remote.File("/a.txt", "new");
        _prompts.Overwrite = Enum.Parse<OverwriteAnswer>(answer);

        OperationReport report = Download(_remote.Entry("/a.txt"));

        Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
        Assert.That(_prompts.Questions.Single().Path, Is.EqualTo(path));
        Assert.That((report.Done, report.Skipped), Is.EqualTo((done, skipped)));
    }

    [TestCase(nameof(OverwriteAnswer.SkipAll), "old")]
    [TestCase(nameof(OverwriteAnswer.OverwriteAll), "new")]
    public void AnAnswerForAllFilesIsAskedOnce(string answer, string expected)
    {
        LocalFile("old", "a.txt");
        LocalFile("old", "b.txt");
        _remote.File("/a.txt", "new").File("/b.txt", "new");
        _prompts.Overwrite = Enum.Parse<OverwriteAnswer>(answer);

        Download(_remote.Entry("/a.txt"), _remote.Entry("/b.txt"));

        Assert.That(_prompts.Questions, Has.Count.EqualTo(1));
        Assert.That(File.ReadAllText(Local("a.txt")), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(Local("b.txt")), Is.EqualTo(expected));
    }

    [Test]
    public void CancelInTheQuestionEndsTheDownload()
    {
        LocalFile("old", "a.txt");
        _remote.File("/a.txt", "new").File("/b.txt", "new");

        Assert.Throws<OperationCanceledException>(() => Download(_remote.Entry("/a.txt"), _remote.Entry("/b.txt")));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/a.txt" }));
        Assert.That(File.ReadAllText(Local("a.txt")), Is.EqualTo("old"));
    }

    [Test]
    public void ADownloadThatFailsKeepsTheExistingFileAndTheOthersGoOn()
    {
        LocalFile("old", "a.txt");
        _remote.File("/a.txt", "new").File("/b.txt", "new");
        _prompts.Overwrite = OverwriteAnswer.Overwrite;
        _remote.DuringDownload = (path, _) =>
        {
            if (path == "/a.txt")
            {
                throw new IOException("Synthetic failure.");
            }
        };

        OperationReport report = Download(_remote.Entry("/a.txt"), _remote.Entry("/b.txt"));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/a.txt", "chosen/b.txt" }));
        Assert.That(File.ReadAllText(Local("a.txt")), Is.EqualTo("old"));
        Assert.That(report.Failures.Single(), Is.EqualTo("/a.txt: Synthetic failure."));
        Assert.That(report.Done, Is.EqualTo(1));
    }

    [Test]
    public void ALostConnectionEndsTheDownloadAndKeepsTheExistingFile()
    {
        LocalFile("old", "a.txt");
        _remote.File("/a.txt", "new").File("/b.txt", "new");
        _prompts.Overwrite = OverwriteAnswer.Overwrite;
        _remote.DuringDownload = (_, _) =>
        {
            _remote.Abort();
            throw new IOException("Synthetic loss.");
        };

        Assert.Throws<IOException>(() => Download(_remote.Entry("/a.txt"), _remote.Entry("/b.txt")));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/a.txt" }));
        Assert.That(File.ReadAllText(Local("a.txt")), Is.EqualTo("old"));
    }

    [Test]
    public void ACancelledDownloadKeepsTheExistingFile()
    {
        LocalFile("old", "a.txt");
        _remote.File("/a.txt", "new");
        _prompts.Overwrite = OverwriteAnswer.Overwrite;
        _remote.DuringDownload = (_, _) => _cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => Download(_remote.Entry("/a.txt")));

        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/a.txt" }));
        Assert.That(File.ReadAllText(Local("a.txt")), Is.EqualTo("old"));
    }

    [Test]
    public void AFileThatAppearsDuringTheDownloadIsNotReplaced()
    {
        _remote.File("/a.txt", "new");
        _remote.DuringDownload = (_, _) => LocalFile("other program", "a.txt");

        OperationReport report = Download(_remote.Entry("/a.txt"));

        Assert.That(report.Failed, Is.EqualTo(1));
        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/a.txt" }));
        Assert.That(File.ReadAllText(Local("a.txt")), Is.EqualTo("other program"));
    }

    [Test]
    public void ALocalLinkDoesNotLeadTheDownloadOutOfTheFolder()
    {
        string outside = _temp.File("outside");
        Directory.CreateDirectory(outside);
        Junction.Create(Local("data"), outside);
        _remote.Folder("/data").File("/data/a.txt");

        OperationReport report = Download(_remote.Entry("/data"));

        Assert.That(Directory.GetFileSystemEntries(outside), Is.Empty);
        Assert.That(report.Failures.Single(), Does.EndWith(Texts.LocalIsLink));
        Assert.That(_remote.Calls, Is.Empty);
    }

    [Test]
    public void AFileDoesNotReplaceAFolderAndAFolderDoesNotReplaceAFile()
    {
        LocalFile("x", "a", "x.txt");
        LocalFile("x", "b");
        _remote.File("/a").Folder("/b").File("/b/c");

        OperationReport report = Download(_remote.Entry("/a"), _remote.Entry("/b"));

        Assert.That(report.Failed, Is.EqualTo(2));
        Assert.That(LocalPaths(), Is.EqualTo(new[] { "chosen/a", "chosen/a/x.txt", "chosen/b" }));
    }

    [Test]
    public void AFolderIsUploadedWithEverythingInIt()
    {
        LocalFile("first", "data", "a.txt");
        LocalFile("second", "data", "inner", "b.txt");
        _remote.Folder("/home");

        OperationReport report = Upload("/home", Local("data"));

        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/home", "/home/data", "/home/data/a.txt", "/home/data/inner", "/home/data/inner/b.txt" }));
        Assert.That(_remote.Content("/home/data/inner/b.txt"), Is.EqualTo("second"));
        Assert.That(report.Done, Is.EqualTo(2));
        Assert.That(report.Failed, Is.Zero);
    }

    [TestCase("a.txt", nameof(OverwriteAnswer.Skip), "old")]
    [TestCase("a.txt", nameof(OverwriteAnswer.Overwrite), "new")]
    [TestCase("A.TXT", nameof(OverwriteAnswer.Skip), "old")]
    public void AnExistingRemoteFileIsReplacedOnlyIfTheUserWantsIt(string existing, string answer, string expected)
    {
        _remote.File("/" + existing, "old");
        _prompts.Overwrite = Enum.Parse<OverwriteAnswer>(answer);

        Upload("/", LocalFile("new", "a.txt"));

        Assert.That(_prompts.Questions.Single().Path, Is.EqualTo("/" + existing));
        Assert.That(_remote.Content("/" + existing), Is.EqualTo(expected));
    }

    [Test]
    public void AnUploadDoesNotGoThroughALinkToAFolder()
    {
        LocalFile("new", "data", "a.txt");
        _remote.Folder("/other").Link("/data", "/other");

        OperationReport report = Upload("/", Local("data"));

        Assert.That(report.Failed, Is.EqualTo(1));
        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/data", "/other" }));
    }

    [Test]
    public void ALinkInsideALocalFolderIsNotUploaded()
    {
        string outside = _temp.File("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "private.txt"), "private");
        LocalFile("new", "data", "a.txt");
        Junction.Create(Local("data", "link"), outside);

        OperationReport report = Upload("/", Local("data"));

        Assert.That(report.Failures.Single(), Does.EndWith(Texts.IsLink));
        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/data", "/data/a.txt" }));
    }

    [Test]
    public void AFolderIsDeletedButNotWhatALinkInItLeadsTo()
    {
        _remote.Folder("/keep").File("/keep/file").Folder("/data").File("/data/a").Folder("/data/inner").Link("/data/inner/folder", "/keep").Link("/data/inner/file", "/keep/file");

        OperationReport report = Change().Delete("/", [_remote.Entry("/data")]);

        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/keep", "/keep/file" }));
        Assert.That(report.Done, Is.EqualTo(5));
        Assert.That(report.Failed, Is.Zero);
    }

    [Test]
    public void OfALinkOnlyTheLinkIsDeleted()
    {
        _remote.Folder("/keep").File("/keep/file").Link("/link", "/keep");

        Change().Delete("/", [_remote.Entry("/link")]);

        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/keep", "/keep/file" }));
    }

    [Test]
    public void AnEntryThatChangedSinceItWasShownIsNotDeleted()
    {
        _remote.Folder("/keep").File("/keep/file").Folder("/data").File("/gone");
        RemoteEntry[] seen = [_remote.Entry("/data"), _remote.Entry("/gone")];
        _remote.Remove("/gone");
        _remote.Link("/data", "/keep");

        OperationReport report = Change().Delete("/", seen);

        Assert.That(report.Failed, Is.EqualTo(2));
        Assert.That(_remote.Calls, Is.Empty);
    }

    [Test]
    public void AFolderThatIsReplacedByALinkDuringTheDeletionIsNotEmptied()
    {
        _remote.Folder("/keep").File("/keep/file").Folder("/data").Folder("/data/inner");
        _remote.Before = call =>
        {
            if (call == "list /data/inner")
            {
                _remote.Remove("/data/inner");
                _remote.Link("/data/inner", "/keep");
            }
        };

        OperationReport report = Change().Delete("/", [_remote.Entry("/data")]);

        Assert.That(report.Failed, Is.EqualTo(1));
        Assert.That(_remote.Calls, Is.Empty);
    }

    [Test]
    public void AFolderWithAFileThatCannotBeDeletedStays()
    {
        _remote.Folder("/data").File("/data/a").File("/data/b");
        _remote.Before = call =>
        {
            if (call == "delete /data/a")
            {
                throw new IOException("Synthetic refusal.");
            }
        };

        OperationReport report = Change().Delete("/", [_remote.Entry("/data")]);

        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/data", "/data/a" }));
        Assert.That(report.Failures, Is.EqualTo(new[] { "/data/a: Synthetic refusal." }));
    }

    [Test]
    public void ACancelledDeletionStops()
    {
        _remote.File("/a").File("/b");
        _remote.Before = call =>
        {
            if (call == "delete /a")
            {
                _cancellation.Cancel();
            }
        };

        Assert.Throws<OperationCanceledException>(() => Change().Delete("/", [_remote.Entry("/a"), _remote.Entry("/b")]));

        Assert.That(_remote.Paths, Is.EqualTo(new[] { "/b" }));
    }

    [Test]
    public void AnEntryIsRenamedWithinItsFolder()
    {
        _remote.Folder("/data").Link("/data/old", "/keep").File("/data/taken");

        Change().Rename("/data", _remote.Entry("/data/old"), "new");

        Assert.That(_remote.Calls, Is.EqualTo(new[] { "rename /data/old /data/new" }));
        foreach (string name in new[] { "taken", "../out", "..", "" })
        {
            Assert.Throws<IOException>(() => Change().Rename("/data", _remote.Entry("/data/new"), name), name);
        }

        Assert.That(_remote.Calls, Has.Count.EqualTo(1));
    }

    [Test]
    public void AFolderIsCreatedIfTheNameIsFree()
    {
        _remote.Link("/taken", "/nowhere");

        Change().CreateFolder("/", "new");

        Assert.Throws<IOException>(() => Change().CreateFolder("/", "taken"));
        Assert.Throws<IOException>(() => Change().CreateFolder("/", "a/b"));
        Assert.That(_remote.Calls, Is.EqualTo(new[] { "mkdir /new" }));
    }
}
