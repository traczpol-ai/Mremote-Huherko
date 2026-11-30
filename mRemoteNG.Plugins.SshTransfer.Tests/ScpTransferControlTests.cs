using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using mRemoteNG.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace mRemoteNG.Plugins.SshTransfer.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class ScpTransferControlTests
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
        _file = new TemporaryFile(100_000);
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

    private FakeScpTransferService Held()
    {
        FakeScpTransferService transfer = new(_file.Path);
        transfer.Scp.Hold = true;
        return transfer;
    }

    [Test]
    public void ClosingTheTabStopsARunningScpUpload()
    {
        FakeScpTransferService transfer = Held();
        TransferSession session = _control.StartScp(transfer);
        Assert.That(_button.Enabled, Is.False);
        Assert.That(transfer.Scp.Waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);

        _control.Dispose();

        Assert.That(SpinWait.SpinUntil(() => session.IsFinished && transfer.Events.Contains("dispose"), TimeSpan.FromSeconds(20)), Is.True);
        Assert.DoesNotThrow(_uiThread.RunQueued);
        Assert.That(session.State, Is.EqualTo(TransferState.Cancelled));
        Assert.That(_messages.Completed, Is.Zero);
        _file.AssertReleased();
    }

    [Test]
    public void AProgressReportForAClosedControlIsIgnored()
    {
        FakeScpTransferService transfer = new(_file.Path);
        transfer.Scp.Steps.AddRange([(10, 100), (60, 100)]);
        using ManualResetEventSlim firstStep = new(false);
        using ManualResetEventSlim closed = new(false);
        transfer.Scp.OnStep = () =>
        {
            firstStep.Set();
            closed.Wait(TimeSpan.FromSeconds(20));
        };
        TransferSession session = _control.StartScp(transfer);
        Assert.That(firstStep.Wait(TimeSpan.FromSeconds(20)), Is.True);

        _control.Dispose();
        closed.Set();

        Assert.That(SpinWait.SpinUntil(() => session.IsFinished, TimeSpan.FromSeconds(20)), Is.True);
        Assert.DoesNotThrow(_uiThread.RunQueued);
        Assert.That(session.State, Is.EqualTo(TransferState.Cancelled));
    }

    [Test]
    public void ASecondScpTransferDoesNotStartWhileOneIsRunning()
    {
        FakeScpTransferService first = Held();
        _control.StartScp(first);
        FakeScpTransferService second = new(_file.Path);

        Assert.That(_control.StartScp(second), Is.Null);

        Assert.That(second.Events, Is.Empty);
        Assert.That(first.Scp.Waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);
        first.Scp.Answer();
        WaitForTheTransferToEnd();
    }

    [Test]
    public void AnScpTransferCanBeRepeatedAfterSuccess()
    {
        TransferSession first = _control.StartScp(new FakeScpTransferService(_file.Path));
        WaitForTheTransferToEnd();
        Assert.That(_bar.Value, Is.EqualTo(100));
        FakeScpTransferService held = Held();

        TransferSession second = _control.StartScp(held);

        Assert.That(_bar.Value, Is.LessThan(100));
        Assert.That(held.Scp.Waiting.Wait(TimeSpan.FromSeconds(20)), Is.True);
        held.Scp.Answer();
        WaitForTheTransferToEnd();
        Assert.That(first.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(second.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_messages.Completed, Is.EqualTo(2));
    }

    [Test]
    public void AnScpTransferCanBeRepeatedAfterAnError()
    {
        FakeScpTransferService failing = new(_file.Path);
        failing.Scp.Result = new IOException("Synthetic upload failure.");
        TransferSession first = _control.StartScp(failing);
        WaitForTheTransferToEnd();
        Assert.That(_bar.Value, Is.Zero);
        Assert.That(_messages.Completed, Is.Zero);

        TransferSession second = _control.StartScp(new FakeScpTransferService(_file.Path));
        WaitForTheTransferToEnd();

        Assert.That(first.State, Is.EqualTo(TransferState.Failed));
        Assert.That(second.State, Is.EqualTo(TransferState.Succeeded));
        Assert.That(_bar.Value, Is.EqualTo(100));
        _file.AssertReleased();
    }

    [Test]
    public void TheButtonIsUsableAfterAFailureToConnect()
    {
        FakeScpTransferService transfer = new(_file.Path) { ConnectError = new IOException("Synthetic connection failure.") };

        TransferSession session = _control.StartScp(transfer);

        WaitForTheTransferToEnd();

        Assert.That(session.State, Is.EqualTo(TransferState.Failed));
        Assert.That(_button.Enabled, Is.True);
        Assert.That(_bar.Value, Is.Zero);
    }
}
