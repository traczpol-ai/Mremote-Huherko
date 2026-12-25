using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using HuherkoRemote.App.Update;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>A downloaded update that is not the expected one does not stay on the disk, where someone could start it.</summary>
public class UpdateDownloadTests
{
    private string _folder;
    private string _file;
    private FakeHttpServer _server;
    private HttpClient _client;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("huherko update ").FullName;
        _file = Path.Combine(_folder, "update.msi");
        _server = new FakeHttpServer();
        _client = new HttpClient(_server);
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        Directory.Delete(_folder, true);
    }

    [Test]
    public void ARejectedFileIsDeleted()
    {
        _server.Answer("not a signed installer");
        UpdateInfo update = Update();

        Assert.That(() => Download(update), Throws.Exception);

        Assert.That(_server.Requests, Has.Count.EqualTo(1));
        Assert.That(Directory.GetFiles(_folder), Is.Empty);
        Assert.That(update.UpdateFilePath, Is.Null);
    }

    [Test]
    public void AnIncompleteFileIsDeleted()
    {
        _server.Answer("start of an installer");
        using CancellationTokenSource cancellation = new();

        Assert.That(() => AppUpdater.DownloadAndVerifyAsync(_client, Update(), new CancelAtFirstReport(cancellation), cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());

        Assert.That(Directory.GetFiles(_folder), Is.Empty);
    }

    // The user may have chosen a file that is already there.
    [Test]
    public void WithoutAnAnswerFromTheServerAnExistingFileStays()
    {
        File.WriteAllText(_file, "of the user");
        _server.Answer("not found", HttpStatusCode.NotFound);

        Assert.That(() => Download(Update()), Throws.TypeOf<HttpRequestException>());

        Assert.That(File.ReadAllText(_file), Is.EqualTo("of the user"));
    }

    private System.Threading.Tasks.Task Download(UpdateInfo update) =>
        AppUpdater.DownloadAndVerifyAsync(_client, update, new Progress<int>(), CancellationToken.None);

    private UpdateInfo Update()
    {
        UpdateInfo update = UpdateInfo.FromString("""
            Version: 99.0.0.0
            dURL: https://updates.example.local/update.msi
            clURL: https://updates.example.local/changes.txt
            CertificateThumbprint: 0000000000000000000000000000000000000000
            Checksum: 00
            """);
        Assert.That(update.IsValid, Is.True);
        update.UpdateFilePath = _file;
        return update;
    }

    private sealed class CancelAtFirstReport(CancellationTokenSource cancellation) : IProgress<int>
    {
        public void Report(int value) => cancellation.Cancel();
    }
}
