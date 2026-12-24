using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class SshTransferControlTests
{
    private TemporaryFile _file;
    private RecordingMessages _messages;
    private QueueingSynchronizationContext _uiThread;
    private SynchronizationContext _previousContext;
    private SshTransferControl _control;
    private Button _button;
    private ProgressBar _bar;

    [SetUp]
    public void SetUp()
    {
        _file = new TemporaryFile();
        _messages = new RecordingMessages();
        _previousContext = SynchronizationContext.Current;
        _control = new SshTransferControl(new FakePluginContext(_messages));
        _button = Descendants(_control).OfType<Button>().Single(button => button.Text == "Transfer");
        _bar = Descendants(_control).OfType<ProgressBar>().Single();
        _uiThread = new QueueingSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(_uiThread);
    }

    [TearDown]
    public void TearDown()
    {
        _control.Dispose();
        SynchronizationContext.SetSynchronizationContext(_previousContext);
        _file.Dispose();
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private void WaitForTheTransferToEnd()
    {
        bool ended = SpinWait.SpinUntil(
            () =>
            {
                _uiThread.RunQueued();
                return _button.Enabled;
            },
            TimeSpan.FromSeconds(20));
        Assert.That(ended, Is.True, "The button was not enabled again.");
    }

    [Test]
    public void ClosingTheTabStopsARunningSftpUpload()
    {
        FakeTransferService transfer = new(_file.Path);
        transfer.Sftp.Hold = true;
        TransferSession session = _control.Start(transfer);
        Assert.That(_button.Enabled, Is.False);
        Assert.That(SpinWait.SpinUntil(() => transfer.Sftp.Upload is not null, TimeSpan.FromSeconds(20)), Is.True);

        _control.Dispose();

        // Connecting and the end of the transfer each post two updates, the last ones to the closed control.
        Assert.That(SpinWait.SpinUntil(() => _uiThread.Posted >= 4, TimeSpan.FromSeconds(20)), Is.True);
        Assert.DoesNotThrow(_uiThread.RunQueued);
        Assert.That(session.State, Is.EqualTo(TransferState.Cancelled));
        Assert.That(_messages.Completed, Is.Zero);
        Assert.That(transfer.Sftp.EndCalls, Is.EqualTo(1));
        Assert.That(transfer.Events, Has.Member("dispose"));
        _file.AssertReleased();
    }

    [Test]
    public void ASecondTransferDoesNotStartWhileOneIsRunning()
    {
        FakeTransferService first = new(_file.Path);
        first.Sftp.Hold = true;
        _control.Start(first);
        FakeTransferService second = new(_file.Path);

        Assert.That(_control.Start(second), Is.Null);

        Assert.That(second.Events, Is.Empty);
        Assert.That(SpinWait.SpinUntil(() => first.Sftp.Upload is not null, TimeSpan.FromSeconds(20)), Is.True);
        first.Sftp.Upload.Complete();
        WaitForTheTransferToEnd();
    }

    [Test]
    public void ATransferCanBeRepeatedAfterSuccess()
    {
        TransferSession first = _control.Start(new FakeTransferService(_file.Path));
        WaitForTheTransferToEnd();
        Assert.That(_bar.Value, Is.EqualTo(100));
        FakeTransferService held = new(_file.Path);
        held.Sftp.Hold = true;

        TransferSession second = _control.Start(held);

        Assert.That(_bar.Value, Is.Zero);
        Assert.That(SpinWait.SpinUntil(() => held.Sftp.Upload is not null, TimeSpan.FromSeconds(20)), Is.True);
        held.Sftp.Upload.Complete();
        WaitForTheTransferToEnd();
        Assert.That(first.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(second.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_messages.Completed, Is.EqualTo(2));
    }

    [Test]
    public void ATransferCanBeRepeatedAfterAnError()
    {
        FakeTransferService failing = new(_file.Path);
        failing.Sftp.Result = new IOException("Synthetic upload failure.");
        TransferSession first = _control.Start(failing);
        WaitForTheTransferToEnd();
        Assert.That(_bar.Value, Is.Zero);
        Assert.That(_messages.Completed, Is.Zero);

        TransferSession second = _control.Start(new FakeTransferService(_file.Path));
        WaitForTheTransferToEnd();

        Assert.That(first.State, Is.EqualTo(TransferState.Failed));
        Assert.That(second.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_bar.Value, Is.EqualTo(100));
        Assert.That(_messages.Completed, Is.EqualTo(1));
        _file.AssertReleased();
    }

    [Test]
    public void TheButtonIsUsableAfterAFailureToConnect()
    {
        FakeTransferService transfer = new(_file.Path) { ConnectError = new IOException("Synthetic connection failure.") };

        TransferSession session = _control.Start(transfer);
        WaitForTheTransferToEnd();

        Assert.That(session.State, Is.EqualTo(TransferState.Failed));
        Assert.That(_button.Enabled, Is.True);
        Assert.That(_bar.Value, Is.Zero);
    }
}
