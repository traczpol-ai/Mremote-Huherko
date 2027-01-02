using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using VncSharpCore;

namespace HuherkoRemote.Tests.Connection.Protocol;

// The client draws with pointers at the position that the server names, and reserves the memory for lengths that the
// server names. A server can be hostile, and VNC lets anybody on the way change what it sends.
[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class VncServerDataTests
{
    private const int Raw = 0;
    private const int CopyRect = 1;
    private const int Zrle = 16;
    private static readonly byte[] Pixel = [1, 2, 3, 0];
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private VncTestServer _server;
    private RemoteDesktop _desktop;
    private int _lost;
    private int _clipboardChanges;

    [SetUp]
    public void SetUp()
    {
        _server = new VncTestServer();
        _desktop = new RemoteDesktop { VncPort = _server.Port };
        _lost = 0;
        _clipboardChanges = 0;
        _desktop.ConnectionLost += (_, _) => _lost++;
        _desktop.ClipboardChanged += (_, _) => _clipboardChanges++;
        // The thread which reads from the server calls the control through its window.
        _ = _desktop.Handle;
    }

    [TearDown]
    public void TearDown()
    {
        _desktop.Dispose();
        _server.Dispose();
    }

    [Test]
    public void ARectangleInTheLastCornerIsDrawn()
    {
        _server.Messages = VncTestServer.Update(LastPixel());

        _desktop.Connect("127.0.0.1");

        WaitForTheLastPixel();
        Assert.That(_lost, Is.Zero);
    }

    [TestCase(0, VncTestServer.Height, 1, 1)]
    [TestCase(VncTestServer.Width, 0, 1, 1)]
    [TestCase(VncTestServer.Width - 1, VncTestServer.Height - 1, 2, 1)]
    [TestCase(10, 60000, 1, 1)]
    public void ARectangleOutsideOfTheScreenEndsTheConnection(int x, int y, int width, int height)
    {
        byte[] pixels = new byte[4 * width * height];
        _server.Messages = VncTestServer.Update(VncTestServer.Rectangle((ushort)x, (ushort)y, (ushort)width, (ushort)height, Raw, pixels));

        _desktop.Connect("127.0.0.1");

        WaitForTheEnd();
    }

    [Test]
    public void ACopyFromOutsideOfTheScreenEndsTheConnection()
    {
        _server.Messages = VncTestServer.Update(VncTestServer.Rectangle(0, 0, 4, 4, CopyRect,
            [.. VncTestServer.BigEndian((ushort)10), .. VncTestServer.BigEndian((ushort)60000)]));

        _desktop.Connect("127.0.0.1");

        WaitForTheEnd();
    }

    [Test]
    public void AnEmptyRectangleIsIgnoredWhereverItIs()
    {
        _server.Messages = VncTestServer.Update(VncTestServer.Rectangle(500, 500, 0, 0, Raw), LastPixel());

        _desktop.Connect("127.0.0.1");

        WaitForTheLastPixel();
        Assert.That(_lost, Is.Zero);
    }

    [Test]
    public void ARectangleThatGrowsWithoutEndWhenItIsDecompressedEndsTheConnection()
    {
        using MemoryStream compressed = new();
        using (ZLibStream zlib = new(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(new byte[50_000_000]);
            zlib.Flush();
            byte[] data = compressed.ToArray();
            _server.Messages = VncTestServer.Update(VncTestServer.Rectangle(0, 0, VncTestServer.Width, VncTestServer.Height, Zrle,
                [.. VncTestServer.BigEndian((uint)data.Length), .. data]));
        }

        _desktop.Connect("127.0.0.1");

        WaitForTheEnd();
    }

    [Test]
    public void AScreenOfAnImpossibleSizeIsRefused()
    {
        _server.AnnouncedSize = (40000, 40000);

        Assert.That(() => _desktop.Connect("127.0.0.1"), Throws.InstanceOf<VncProtocolException>().With.Message.Contains("40000 x 40000"));
    }

    [Test]
    public void ANameOfImpossibleLengthIsRefused()
    {
        _server.AnnouncedNameLength = int.MaxValue;

        Assert.That(() => _desktop.Connect("127.0.0.1"), Throws.InstanceOf<VncProtocolException>());
    }

    [Test]
    public void TheClipboardOfTheServerCanBeIgnored()
    {
        _desktop.AcceptServerClipboard = false;
        _server.Messages = [.. VncTestServer.CutText(200_000, new byte[200_000]), .. VncTestServer.Update(LastPixel())];

        _desktop.Connect("127.0.0.1");

        WaitForTheLastPixel();
        Assert.That(_clipboardChanges, Is.Zero);
        Assert.That(_lost, Is.Zero);
    }

    [Test]
    public void ATextThatIsTooLongForTheClipboardIsSkipped()
    {
        const int length = 17 * 1024 * 1024;
        _server.Messages = [.. VncTestServer.CutText(length, new byte[length]), .. VncTestServer.Update(LastPixel())];

        _desktop.Connect("127.0.0.1");

        WaitForTheLastPixel();
        Assert.That(_clipboardChanges, Is.Zero);
        Assert.That(_lost, Is.Zero);
    }

    private static byte[] LastPixel() =>
        VncTestServer.Rectangle(VncTestServer.Width - 1, VncTestServer.Height - 1, 1, 1, Raw, Pixel);

    private void WaitForTheLastPixel()
    {
        Color expected = Color.FromArgb(255, 3, 2, 1);
        PumpMessagesUntil(() => _lost > 0 || ColorOfTheLastPixel() == expected);
        Assert.That(ColorOfTheLastPixel(), Is.EqualTo(expected));
    }

    private Color ColorOfTheLastPixel() => ((Bitmap)_desktop.Desktop).GetPixel(VncTestServer.Width - 1, VncTestServer.Height - 1);

    private void WaitForTheEnd()
    {
        PumpMessagesUntil(() => _lost > 0);
        Assert.That(_lost, Is.EqualTo(1));
        Assert.That(_desktop.IsConnected, Is.False);
    }

    private static void PumpMessagesUntil(Func<bool> condition)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (!condition() && elapsed.Elapsed < Patience)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }
}
