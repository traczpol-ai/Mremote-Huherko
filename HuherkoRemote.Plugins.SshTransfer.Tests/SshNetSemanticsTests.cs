using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>The behaviour of the referenced SSH.NET on which the upload relies. No server is needed.</summary>
[TestFixture]
public class SshNetSemanticsTests
{
    [Test]
    public void AFailedUploadIsReportedOnlyByEndUploadFile()
    {
        using SftpClient client = new("127.0.0.1", 22, "synthetic", "synthetic");
        using MemoryStream input = new([1, 2, 3]);
        IAsyncResult upload = null;

        Assert.DoesNotThrow(() => upload = client.BeginUploadFile(input, "synthetic"));

        Assert.That(upload.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(20)), Is.True);
        Assert.That(upload.IsCompleted, Is.True);
        Assert.Throws<SshConnectionException>(() => client.EndUploadFile(upload));
        Assert.Throws<ArgumentException>(() => client.EndUploadFile(upload));
    }

    [Test]
    public void TheUploadThrowsThatFailureAndReleasesTheFile()
    {
        using TemporaryFile file = new();
        using SftpClient client = new("127.0.0.1", 22, "synthetic", "synthetic");
        SshNetSftpUploadClient adapter = new(client, client.Dispose);

        Assert.Throws<SshConnectionException>(() =>
            SftpUpload.Run(adapter, file.Path, "synthetic", (_, _) => { }, _ => { }, CancellationToken.None));

        file.AssertReleased();
    }

    [Test]
    public void TheSocketOfAClientCanStillBeReached()
    {
        Type session = typeof(BaseClient).Assembly.GetType("Renci.SshNet.Session", throwOnError: true);

        Assert.That(SshNetSocket.SessionProperty, Is.Not.Null);
        Assert.That(SshNetSocket.SessionProperty.PropertyType.IsAssignableFrom(session), Is.True);
        Assert.That(SshNetSocket.SocketField(session)?.FieldType, Is.EqualTo(typeof(Socket)));
    }

    [Test]
    public void AClientWithoutAConnectionHasNoSocketToClose()
    {
        using SftpClient client = new("127.0.0.1", 22, "synthetic", "synthetic");
        List<string> log = [];

        Assert.That(SshNetSocket.TryClose(client, log.Add), Is.False);

        Assert.That(log, Has.Count.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AnUploadWithoutAConnectionIsRefused(bool sftp)
    {
        using TemporaryFile file = new();
        SshTransferProtocol protocol = sftp ? SshTransferProtocol.Sftp : SshTransferProtocol.Scp;
        using SecureTransferService service = Services.Create("127.0.0.1", 22, "synthetic", "synthetic", protocol, file.Path, "synthetic");

        Assert.Throws<InvalidOperationException>(() => service.Upload((_, _) => { }, _ => { }, CancellationToken.None));

        file.AssertReleased();
    }
}
