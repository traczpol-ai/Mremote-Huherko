using System;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class ControlTransferViewTests
{
    private UserControl _owner;
    private ProgressBar _bar;
    private Button _button;
    private QueueingSynchronizationContext _uiThread;
    private ControlTransferView _view;

    [SetUp]
    public void SetUp()
    {
        _owner = new UserControl();
        _bar = new ProgressBar();
        _button = new Button();
        _owner.Controls.AddRange([_bar, _button]);
        _uiThread = new QueueingSynchronizationContext();
        _view = new ControlTransferView(_owner, _bar, _button, _uiThread);
    }

    [TearDown]
    public void TearDown() => _owner.Dispose();

    private static void OnWorkerThread(Action action)
    {
        Exception failure = null;
        Thread thread = new(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromSeconds(20)), Is.True, "The worker thread waited for the UI thread.");
        Assert.That(failure, Is.Null);
    }

    [Test]
    public void UpdatesOnTheUiThreadApplyAtOnce()
    {
        _view.SetTransferRunning(true);
        _view.ShowProgress(40);

        Assert.That(_button.Enabled, Is.False);
        Assert.That(_bar.Value, Is.EqualTo(40));
        Assert.That(_uiThread.Posted, Is.Zero);
    }

    [Test]
    public void ProgressFromAWorkerThreadIsAppliedByTheUiThread()
    {
        OnWorkerThread(() => _view.ShowProgress(40));

        Assert.That(_bar.Value, Is.Zero);
        _uiThread.RunQueued();
        Assert.That(_bar.Value, Is.EqualTo(40));
    }

    [TestCase(-5, 0)]
    [TestCase(250, 100)]
    public void ProgressOutsideTheRangeIsLimited(int percent, int expected)
    {
        _view.ShowProgress(50);

        _view.ShowProgress(percent);

        Assert.That(_bar.Value, Is.EqualTo(expected));
    }

    [Test]
    public void AnUpdateQueuedBeforeTheControlWasClosedIsIgnored()
    {
        OnWorkerThread(() =>
        {
            _view.ShowProgress(40);
            _view.SetTransferRunning(true);
        });

        _owner.Dispose();

        Assert.DoesNotThrow(_uiThread.RunQueued);
        Assert.That(_bar.Value, Is.Zero);
    }

    [Test]
    public void AnUpdateAfterTheControlWasClosedIsIgnored()
    {
        _owner.Dispose();

        OnWorkerThread(() => _view.ShowProgress(40));

        Assert.DoesNotThrow(_uiThread.RunQueued);
        Assert.That(_bar.Value, Is.Zero);
    }

    [Test]
    public void AUiThreadWhichIsShuttingDownDoesNotFailTheTransfer()
    {
        _uiThread.PostError = new InvalidOperationException("Synthetic shutdown.");

        OnWorkerThread(() => _view.ShowProgress(40));
    }
}
