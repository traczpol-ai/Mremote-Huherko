using System;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI
{
    /// <summary>
    /// The exceptions raised here are deliberate. Each test attaches its own guard, which takes the place
    /// of the assembly wide one until it is disposed.
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class UiThreadExceptionGuardTests
    {
        private const string FailureMessage = "Deliberate UI thread failure";

        [Test]
        public void ExceptionRaisedWhileAHandleIsCreatedIsRecorded()
        {
            using UiThreadExceptionGuard guard = new();
            using ThrowingControl control = new();

            _ = control.Handle;

            Assert.That(guard.GetExceptions(), Has.Count.EqualTo(1));
            Assert.That(guard.GetExceptions()[0].Message, Is.EqualTo(FailureMessage));
            AssertionException failure = Assert.Throws<AssertionException>(guard.ThrowIfAny);
            Assert.That(failure.Message, Does.Contain(FailureMessage));
            Assert.That(failure.Message, Does.Contain(nameof(ExceptionRaisedWhileAHandleIsCreatedIsRecorded)));
        }

        [Test]
        public void ExceptionRaisedByAPostedCallbackIsRecorded()
        {
            using UiThreadExceptionGuard guard = new();
            using Control control = new();
            _ = control.Handle;

            control.BeginInvoke(new Action(() => throw new InvalidOperationException(FailureMessage)));
            Application.DoEvents();

            Assert.That(guard.GetExceptions(), Has.Count.EqualTo(1));
            Assert.That(guard.GetExceptions()[0].Message, Is.EqualTo(FailureMessage));
        }

        [Test]
        public void DisposingAnInnerGuardRestoresTheOuterOne()
        {
            using UiThreadExceptionGuard outer = new();
            UiThreadExceptionGuard inner = new();
            inner.Dispose();

            using ThrowingControl control = new();
            _ = control.Handle;

            Assert.That(UiThreadExceptionGuard.Current, Is.SameAs(outer));
            Assert.That(outer.GetExceptions(), Has.Count.EqualTo(1));
            Assert.That(inner.GetExceptions(), Is.Empty);
        }

        [Test]
        public void GuardWithoutExceptionsDoesNotFail()
        {
            using UiThreadExceptionGuard guard = new();
            using Control control = new();

            _ = control.Handle;

            Assert.That(guard.GetReport(), Is.Null);
            Assert.DoesNotThrow(guard.ThrowIfAny);
        }

        [Test]
        public void TestActionTurnsAUiThreadExceptionIntoAFailure()
        {
            FailOnUiThreadExceptionAttribute action = new() { RecordDiagnostics = false };
            action.BeforeTest(null);
            using ThrowingControl control = new();
            _ = control.Handle;

            AssertionException failure = Assert.Throws<AssertionException>(() => action.AfterTest(null));

            Assert.That(failure.Message, Does.Contain(FailureMessage));
        }

        [Test]
        public void DiagnosticsShowTheToolTipListeningForTheHandleOfAForm()
        {
            using Form form = new();
            using ToolTip toolTip = new();
            Button button = new();
            form.Controls.Add(button);
            toolTip.SetToolTip(button, "tip");
            form.Show();

            string description = ControlDiagnostics.Describe(form);

            Assert.That(description, Does.Contain("ToolTip.TopLevelCreated"));
            Assert.That(description, Does.Contain("_window is null: False"));
            Assert.That(description, Does.Contain("_tools.Count: 1"));
            Assert.That(description, Does.Not.Contain("unavailable"));
        }

        [Test]
        public void DisposedToolTipNoLongerListensForTheHandleOfAForm()
        {
            using Form form = new();
            ToolTip toolTip = new();
            Button button = new();
            form.Controls.Add(button);
            toolTip.SetToolTip(button, "tip");
            form.Show();

            toolTip.Dispose();

            Assert.That(ControlDiagnostics.Describe(form), Does.Not.Contain("ToolTip.TopLevelCreated"));
        }

        private sealed class ThrowingControl : Control
        {
            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                throw new InvalidOperationException(FailureMessage);
            }
        }
    }
}
