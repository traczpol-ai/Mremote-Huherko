using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>The referenced SSH.NET and the production service. No server is needed.</summary>
[TestFixture]
public class ScpClientSemanticsTests
{
    private static int ClosedPort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Test]
    public void AnUploadWithoutAConnectionThrowsAtOnce()
    {
        using ScpClient client = new("127.0.0.1", 22, "synthetic", "synthetic");
        using MemoryStream source = new([1, 2, 3]);

        Assert.Throws<SshConnectionException>(() => client.Upload(source, "synthetic"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TheServiceRefusesAnUploadWithoutAConnection(bool sftp)
    {
        using TemporaryFile file = new();
        SshTransferProtocol protocol = sftp ? SshTransferProtocol.Sftp : SshTransferProtocol.Scp;
        using SecureTransferService service = Services.Create("127.0.0.1", 22, "synthetic", "synthetic", protocol, file.Path, "synthetic");

        Assert.Throws<InvalidOperationException>(() => service.Upload((_, _) => { }, _ => { }, CancellationToken.None));
        file.AssertReleased();
    }

    // The server's shell reads the remote path, so nothing in it may be run or expanded there.
    [TestCase("/tmp/file name", "'/tmp/file name'")]
    [TestCase("/tmp/$(id)", "'/tmp/$(id)'")]
    [TestCase("/tmp/`id`", "'/tmp/`id`'")]
    [TestCase("/tmp/$HOME", "'/tmp/$HOME'")]
    [TestCase("/tmp/a;id|id&", "'/tmp/a;id|id&'")]
    [TestCase("/tmp/a\";id;\"", "'/tmp/a\";id;\"'")]
    [TestCase("/tmp/a\\", "'/tmp/a\\'")]
    [TestCase("/tmp/a\nid", "'/tmp/a\nid'")]
    public void TheRemotePathIsQuotedForTheShellOfTheServer(string path, string quoted)
    {
        using ScpClient client = SecureTransferService.CreateScpClient(new PasswordConnectionInfo("127.0.0.1", 22, "synthetic", "synthetic"));

        Assert.That(client.RemotePathTransformation.Transform(path), Is.EqualTo(quoted));
    }

    [Test]
    public void ASingleQuoteDoesNotEndTheQuotedRemotePath()
    {
        using ScpClient client = SecureTransferService.CreateScpClient(new PasswordConnectionInfo("127.0.0.1", 22, "synthetic", "synthetic"));

        Assert.That(client.RemotePathTransformation.Transform("/tmp/a';id;'"), Is.EqualTo("'/tmp/a'\"'\"';id;'\"'\""));
    }

    [Test]
    public void ARefusedConnectionIsAFailureWithoutThePassword()
    {
        using TemporaryFile file = new();
        RecordingMessages messages = new();
        string password = "Synthetic-Password-" + Guid.NewGuid().ToString("N");
        TransferSession session = new(
            Services.Create("127.0.0.1", ClosedPort(), "synthetic", password, SshTransferProtocol.Scp, file.Path, "synthetic"),
            messages,
            new RecordingView(new EventLog()),
            "connect failed",
            "upload failed");

        Assert.That(session.Connect(), Is.False);

        Assert.That(session.State, Is.EqualTo(TransferState.Failed));
        Assert.That(messages.Errors, Has.Count.EqualTo(1));
        Assert.That(messages.All.Where(message => message.Text.Contains(password)), Is.Empty);
        file.AssertReleased();
    }
}
