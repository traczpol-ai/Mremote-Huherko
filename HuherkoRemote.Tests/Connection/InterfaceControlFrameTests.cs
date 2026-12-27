using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class InterfaceControlFrameTests
{
    private const int Frame = InterfaceControl.FrameWidth;
    private Form _form;

    [SetUp]
    public void SetUp() => _form = new Form
    {
        ClientSize = new Size(300, 200),
        ShowInTaskbar = false,
        FormBorderStyle = FormBorderStyle.None,
        StartPosition = FormStartPosition.Manual,
        Location = Point.Empty
    };

    [TearDown]
    public void TearDown() => _form.Dispose();

    private InterfaceControl Create(ConnectionFrameColor color)
    {
        var control = new InterfaceControl(_form, Substitute.For<ProtocolBase>(), new ConnectionInfo { ConnectionFrameColor = color });
        // Stands for the window of the session, which fills everything it gets
        control.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.Black });
        _form.Show();
        Application.DoEvents();
        return control;
    }

    [Test]
    public void WithoutAColorTheSessionGetsAllOfTheTab()
    {
        InterfaceControl control = Create(ConnectionFrameColor.None);

        Assert.That(control.ClientSize, Is.EqualTo(control.Size));
    }

    [Test]
    public void TheSessionDoesNotCoverTheFrame()
    {
        InterfaceControl control = Create(ConnectionFrameColor.Red);

        Assert.Multiple(() =>
        {
            Assert.That(control.ClientSize, Is.EqualTo(control.Size - new Size(2 * Frame, 2 * Frame)));
            Assert.That(control.Controls[0].Size, Is.EqualTo(control.ClientSize));
            Assert.That(control.PointToScreen(Point.Empty), Is.EqualTo(_form.PointToScreen(new Point(Frame, Frame))));
        });
    }

    [Test]
    public void TheFrameKeepsItsWidthWhenTheTabChangesItsSize()
    {
        InterfaceControl control = Create(ConnectionFrameColor.Green);

        _form.ClientSize = new Size(500, 400);

        Assert.That(control.ClientSize, Is.EqualTo(new Size(500 - 2 * Frame, 400 - 2 * Frame)));
    }

    [Test]
    public void ATabSmallerThanTheFrameIsNoProblem()
    {
        InterfaceControl control = Create(ConnectionFrameColor.Blue);

        Assert.DoesNotThrow(() => control.Size = new Size(3, 3));
        Assert.That(control.ClientSize.Width, Is.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void TheFrameHasTheChosenColor()
    {
        InterfaceControl control = Create(ConnectionFrameColor.Red);
        control.Refresh();
        Application.DoEvents();

        IntPtr deviceContext = HuherkoRemote.App.NativeMethods.GetWindowDC(control.Handle);
        try
        {
            using Graphics graphics = Graphics.FromHdc(deviceContext);
            using var picture = new Bitmap(control.Width, control.Height);
            using (Graphics target = Graphics.FromImage(picture))
            {
                IntPtr source = graphics.GetHdc();
                IntPtr destination = target.GetHdc();
                BitBlt(destination, 0, 0, picture.Width, picture.Height, source, 0, 0, SourceCopy);
                target.ReleaseHdc(destination);
                graphics.ReleaseHdc(source);
            }

            int red = Color.FromArgb(220, 53, 69).ToArgb();
            Assert.Multiple(() =>
            {
                Assert.That(picture.GetPixel(1, 100).ToArgb(), Is.EqualTo(red), "left");
                Assert.That(picture.GetPixel(control.Width - 2, 100).ToArgb(), Is.EqualTo(red), "right");
                Assert.That(picture.GetPixel(100, 1).ToArgb(), Is.EqualTo(red), "top");
                Assert.That(picture.GetPixel(100, control.Height - 2).ToArgb(), Is.EqualTo(red), "bottom");
            });
        }
        finally
        {
            _ = HuherkoRemote.App.NativeMethods.ReleaseDC(control.Handle, deviceContext);
        }
    }

    private const int SourceCopy = 0x00CC0020;

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int operation);
}
