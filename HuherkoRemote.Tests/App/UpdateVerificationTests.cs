using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App.Update;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

/// <summary>
/// Downloads updates from a server on this computer. Only a file with a valid signature of the expected certificate and with
/// the expected checksum may be handed over for the installation. The signed sample is a file of the .NET runtime. Windows
/// checks whether its certificate was revoked, for which it may need the internet.
/// </summary>
public class UpdateVerificationTests
{
    private static readonly byte[] Signed = File.ReadAllBytes(SignedFile);
    private static string SignedFile => Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "coreclr.dll");

    private string _folder;
    private string _file;
    private HttpListener _server;
    private string _address;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("huherko update ").FullName;
        _file = Path.Combine(_folder, "update.msi");
        using (TcpListener free = new(IPAddress.Loopback, 0))
        {
            free.Start();
            _address = $"http://localhost:{((IPEndPoint)free.LocalEndpoint).Port}/";
        }

        _server = new HttpListener();
        _server.Prefixes.Add(_address);
        _server.Start();
    }

    [TearDown]
    public void TearDown()
    {
        _server.Close();
        Directory.Delete(_folder, true);
    }

    [Test]
    public async Task TheExpectedFileIsAccepted()
    {
        UpdateInfo update = Update(Signed);

        await Download(update, Signed);

        Assert.That(update.UpdateFilePath, Is.EqualTo(_file));
        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(Signed));
    }

    [Test]
    public Task ASignedFileWithAnotherChecksumIsRejected() =>
        AssertRejected(Update([1, 2, 3]), Signed, "Hashes");

    [Test]
    public Task AFileOfAnotherSignerIsRejected() =>
        AssertRejected(Update(Signed, new string('0', 40)), Signed, "thumbprint");

    [Test]
    public Task AnUnsignedFileIsRejectedEvenWithTheRightChecksum()
    {
        byte[] unsigned = new byte[4096];
        return AssertRejected(Update(unsigned), unsigned);
    }

    // The certificate in the file is still the expected one.
    [Test]
    public Task AFileChangedAfterItWasSignedIsRejectedEvenWithTheRightChecksum()
    {
        byte[] changed = (byte[])Signed.Clone();
        changed[changed.Length / 2] ^= 0xFF;
        return AssertRejected(Update(changed), changed);
    }

    [Test]
    public void WithoutASignatureTheVersionIsShownButNothingIsDownloaded()
    {
        UpdateInfo update = UpdateInfo.FromString($"""
            Version: 99.0.0.0
            dURL: {_address}update.msi
            clURL: {_address}changes.txt
            Checksum: {Convert.ToHexString(SHA512.HashData(Signed))}
            """);
        update.UpdateFilePath = _file;

        Assert.That((update.IsValid, update.CanBeVerified, update.Version), Is.EqualTo((true, false, new Version(99, 0, 0, 0))));
        // No client, so an attempt to download would fail in another way.
        Assert.ThrowsAsync<InvalidOperationException>(() => AppUpdater.DownloadAndVerifyAsync(null, update, new Progress<int>(), CancellationToken.None));
        Assert.That(Directory.GetFiles(_folder), Is.Empty);
    }

    [Test]
    public Task AFileThatEndsTooEarlyIsRejected() =>
        AssertRejected(Update(Signed), Signed[..(Signed.Length / 2)], announcedLength: Signed.Length);

    private async Task AssertRejected(UpdateInfo update, byte[] content, string message = "", long? announcedLength = null)
    {
        Exception error = await Assert.CatchAsync(() => Download(update, content, announcedLength));

        TestContext.Out.WriteLine(error.Message);
        Assert.That(error.Message, Does.Contain(message));
        // Without a path nothing can be installed, see UpdateWindow and Shutdown.
        Assert.That(update.UpdateFilePath, Is.Null);
        Assert.That(Directory.GetFiles(_folder), Is.Empty);
    }

    private async Task Download(UpdateInfo update, byte[] content, long? announcedLength = null)
    {
        Task server = Task.Run(async () =>
        {
            HttpListenerContext context = await _server.GetContextAsync();
            context.Response.ContentLength64 = announcedLength ?? content.Length;
            await context.Response.OutputStream.WriteAsync(content);
            if (announcedLength == null) context.Response.Close();
            else context.Response.Abort();
        });
        using HttpClient client = new();
        try
        {
            await AppUpdater.DownloadAndVerifyAsync(client, update, new Progress<int>(), CancellationToken.None);
        }
        finally
        {
            await server.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    private UpdateInfo Update(byte[] expected, string thumbprint = null)
    {
#pragma warning disable SYSLIB0057 // There is no other way to get the certificate of a signed file.
        thumbprint ??= new X509Certificate2(X509Certificate.CreateFromSignedFile(SignedFile)).Thumbprint;
#pragma warning restore SYSLIB0057
        UpdateInfo update = UpdateInfo.FromString($"""
            Version: 99.0.0.0
            dURL: {_address}update.msi
            clURL: {_address}changes.txt
            CertificateThumbprint: {thumbprint}
            Checksum: {Convert.ToHexString(SHA512.HashData(expected))}
            """);
        Assert.That(update.IsValid, Is.True);
        update.UpdateFilePath = _file;
        return update;
    }
}
