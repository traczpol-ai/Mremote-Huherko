using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms
{
	[TestFixture]
    [Apartment(ApartmentState.STA)]
    public class PasswordFormTests
    {
        FrmPassword _passwordForm;
        UiThreadSynchronizationContextScope _synchronizationContext;

        [SetUp]
        public void Setup()
        {
            _synchronizationContext = new UiThreadSynchronizationContextScope();
            _passwordForm = CreateWatchedForm();
            _passwordForm.Show();
        }

        [TearDown]
        public void Teardown()
        {
            FrmPassword form = _passwordForm;
            _passwordForm = null;
            try
            {
                if (form == null)
                    return; // SetUp failed before there was a form

                form.Dispose();
                AssertReleased(form);
            }
            finally
            {
                _synchronizationContext?.Dispose();
                _synchronizationContext = null;
            }
        }

        // A UI thread exception report then includes the state of this form.
        private static FrmPassword CreateWatchedForm(bool newPasswordMode = true)
        {
            FrmPassword form = new(newPasswordMode: newPasswordMode);
            UiThreadExceptionGuard.Current?.Watch(form);
            return form;
        }

        private static void AssertReleased(Form form)
        {
            Assert.That(form.IsDisposed, Is.True, "The form was not disposed");
            Assert.That(form.IsHandleCreated, Is.False, "The form still has a window");
            Assert.That(Application.OpenForms.Cast<Form>(), Has.None.SameAs(form), "The form is still open");
        }

        [Test]
		[SetUICulture("en-US")]
        public void PasswordFormText()
        {
            Assert.That(_passwordForm.Text, Does.Match("Huherko Remote password"));
        }

        [Test]
        public void ClickingCancelClosesPasswordForm()
        {
            bool eventFired = false;
            _passwordForm.FormClosed += (o, e) => eventFired = true;
            Button cancelButton = _passwordForm.FindControl<Button>("btnCancel");
            cancelButton.PerformClick();
            Assert.That(eventFired, Is.True);
        }

        [TestCase("", "")]
        [TestCase("ab", "ab")]
        [TestCase("abc", "abc")]
        [TestCase("new password", "different password")]
        public void InvalidNewPasswordDoesNotAcceptDialog(string password, string confirmation)
        {
            _passwordForm.FindControl<TextBox>("txtPassword").Text = password;
            _passwordForm.FindControl<TextBox>("txtVerify").Text = confirmation;

            _passwordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.None));
            Assert.That(_passwordForm.Visible, Is.True);
            Assert.That(_passwordForm.FindControl<Label>("lblStatus").Visible, Is.True);
        }

        [Test]
        public void MatchingNewPasswordAcceptsDialog()
        {
            _passwordForm.FindControl<TextBox>("txtPassword").Text = "new password";
            _passwordForm.FindControl<TextBox>("txtVerify").Text = "new password";

            _passwordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.OK));
        }

        [Test]
        public void ExistingPasswordDoesNotRequireConfirmationOrNewPasswordLength()
        {
            using FrmPassword existingPasswordForm = CreateWatchedForm(newPasswordMode: false);
            existingPasswordForm.Show();
            existingPasswordForm.FindControl<TextBox>("txtPassword").Text = "a";

            existingPasswordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(existingPasswordForm.DialogResult, Is.EqualTo(DialogResult.OK));
        }

        [Test]
        public void PasswordIsHiddenUntilTheEyeIsClicked()
        {
            TextBox passwordTextBox = _passwordForm.FindControl<TextBox>("txtPassword");
            Button showPasswordButton = _passwordForm.FindControl<Button>("btnShowPassword");

            Assert.That(passwordTextBox.UseSystemPasswordChar, Is.True);
            showPasswordButton.PerformClick();
            Assert.That(passwordTextBox.UseSystemPasswordChar, Is.False);
            showPasswordButton.PerformClick();
            Assert.That(passwordTextBox.UseSystemPasswordChar, Is.True);
        }

        [Test]
        public void ShownNewPasswordDoesNotNeedVerification()
        {
            _passwordForm.FindControl<Button>("btnShowPassword").PerformClick();
            _passwordForm.FindControl<TextBox>("txtPassword").Text = "new password";

            _passwordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(_passwordForm.FindControl<TextBox>("txtVerify").Enabled, Is.False);
            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.OK));
        }

        [Test]
        public void ShownNewPasswordMustStillBeLongEnough()
        {
            _passwordForm.FindControl<Button>("btnShowPassword").PerformClick();
            _passwordForm.FindControl<TextBox>("txtPassword").Text = "ab";

            _passwordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.None));
        }

        [Test]
        public void HidingThePasswordAgainNeedsVerificationAgain()
        {
            Button showPasswordButton = _passwordForm.FindControl<Button>("btnShowPassword");
            showPasswordButton.PerformClick();
            _passwordForm.FindControl<TextBox>("txtPassword").Text = "new password";
            showPasswordButton.PerformClick();

            _passwordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(_passwordForm.FindControl<TextBox>("txtVerify").Enabled, Is.True);
            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.None));
        }

        [Test]
        public void ShowingThePasswordKeepsWhatWasTyped()
        {
            TextBox passwordTextBox = _passwordForm.FindControl<TextBox>("txtPassword");
            passwordTextBox.Text = "typed before";

            _passwordForm.FindControl<Button>("btnShowPassword").PerformClick();

            Assert.That(passwordTextBox.Text, Is.EqualTo("typed before"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ButtonsAreFullyVisibleBeforeAndAfterAStatusMessage(bool newPasswordMode)
        {
            using FrmPassword form = CreateWatchedForm(newPasswordMode);
            form.Show();
            AssertButtonsVisible(form);

            form.FindControl<TextBox>("txtPassword").Text = newPasswordMode ? "abc" : "";
            if (newPasswordMode)
                form.FindControl<Button>("btnOK").PerformClick();
            AssertButtonsVisible(form);
        }

        private static void AssertButtonsVisible(Form form)
        {
            foreach (string name in new[] { "btnOK", "btnCancel" })
            {
                Button button = form.FindControl<Button>(name);
                System.Drawing.Rectangle bounds = form.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                Assert.That(form.ClientRectangle.Contains(bounds), Is.True, $"{name} is cut off: {bounds} in {form.ClientRectangle}");
            }
        }

        [Test]
        public void FourCharacterNewPasswordIsAccepted()
        {
            _passwordForm.FindControl<TextBox>("txtPassword").Text = "abcd";
            _passwordForm.FindControl<TextBox>("txtVerify").Text = "abcd";

            _passwordForm.FindControl<Button>("btnOK").PerformClick();

            Assert.That(_passwordForm.DialogResult, Is.EqualTo(DialogResult.OK));
        }

        [Test]
        [SetUICulture("en-US")]
        public void TypingANewPasswordShowsItsStrength()
        {
            Label strengthLabel = _passwordForm.FindControl<Label>("lblStrength");
            Assert.That(strengthLabel.Visible, Is.False);

            _passwordForm.FindControl<TextBox>("txtPassword").Text = "password";
            WaitForStrengthLabel(strengthLabel);

            Assert.That(strengthLabel.Visible, Is.True);
            Assert.That(strengthLabel.Text, Is.EqualTo("Strength: Weak"));
        }

        [Test]
        [SetUICulture("en-US")]
        public void VeryLongPasswordIsNotScoredAndDialogRemainsResponsive()
        {
            _passwordForm.FindControl<TextBox>("txtPassword").Text = new string('a', 10000);

            Label strengthLabel = _passwordForm.FindControl<Label>("lblStrength");
            Assert.That(strengthLabel.Text, Does.Contain("Not estimated"));

            _passwordForm.FindControl<Button>("btnCancel").PerformClick();

            Assert.That(_passwordForm.Visible, Is.False);
        }

        [Test]
        [SetUICulture("en-US")]
        public void StrengthEvaluationFailureShowsUnavailableWithoutCrashing()
        {
            _passwordForm.FindControl<TextBox>("txtPassword").Text = "password";
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(FrmPassword).GetField("_activeStrengthVersion", flags).SetValue(_passwordForm, 1L);
            var completed = new RunWorkerCompletedEventArgs(null, new InvalidOperationException(), false);

            typeof(FrmPassword).GetMethod("StrengthWorker_RunWorkerCompleted", flags)
                .Invoke(_passwordForm, new object[] { null, completed });

            Assert.That(_passwordForm.FindControl<Label>("lblStrength").Text, Is.EqualTo("Strength: Unable to estimate"));
        }

        [Test]
        [SetUICulture("en-US")]
        public void VeryLongPasswordDialogClosesWithoutUiExceptionsAndReleasesItsWindows()
        {
            Assert.That(Thread.CurrentThread.GetApartmentState(), Is.EqualTo(ApartmentState.STA));
            UiThreadExceptionGuard guard = UiThreadExceptionGuard.Current;
            Assert.That(guard, Is.Not.Null, "The assembly wide UI exception guard is missing");

            using FrmPassword form = CreateWatchedForm();
            form.Show();
            Control[] controls = Descendants(form).ToArray();
            TextBox passwordTextBox = form.FindControl<TextBox>("txtPassword");
            Label strengthLabel = form.FindControl<Label>("lblStrength");
            var debounceTimer = GetPrivateField<System.Windows.Forms.Timer>(form, "_strengthDebounceTimer");
            Assert.That(ControlDiagnostics.Describe(form), Does.Contain("ToolTip.TopLevelCreated"));

            passwordTextBox.Text = "password";
            Assert.That(debounceTimer.Enabled, Is.True);
            passwordTextBox.Text = new string('a', 10000);

            Assert.That(debounceTimer.Enabled, Is.False);
            PumpMessagesUntil(() => false, TimeSpan.FromMilliseconds(600)); // twice the debounce interval
            Assert.That(GetPrivateField<BackgroundWorker>(form, "_strengthWorker").IsBusy, Is.False);
            Assert.That(strengthLabel.Text, Does.Contain("Not estimated"));

            form.Close();
            form.Dispose();
            Application.DoEvents();

            AssertReleased(form);
            Assert.That(controls, Is.Not.Empty);
            Assert.That(controls, Has.All.Matches<Control>(c => c.IsDisposed && !c.IsHandleCreated));
            Assert.That(ControlDiagnostics.Describe(form), Does.Not.Contain("ToolTip.TopLevelCreated"));
            Assert.That(guard.GetExceptions(), Is.Empty);
        }

        [Test]
        [SetUICulture("en-US")]
        public void ClosingWhileStrengthIsEvaluatedIgnoresTheLateResult()
        {
            UiThreadExceptionGuard guard = UiThreadExceptionGuard.Current;
            Assert.That(guard, Is.Not.Null, "The assembly wide UI exception guard is missing");

            using FrmPassword form = CreateWatchedForm();
            form.Show();
            Label strengthLabel = form.FindControl<Label>("lblStrength");
            BackgroundWorker worker = GetPrivateField<BackgroundWorker>(form, "_strengthWorker");
            form.FindControl<TextBox>("txtPassword").Text = "password";

            // Start the evaluation without waiting for the debounce timer. Its completion is posted to
            // this thread, so it cannot run before messages are pumped, which is after the form closed.
            typeof(FrmPassword).GetMethod("QueueStrengthEvaluation", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(form, null);
            Assert.That(worker.IsBusy, Is.True);
            form.Close();
            PumpMessagesUntil(() => !worker.IsBusy, TimeSpan.FromSeconds(5));

            Assert.That(worker.IsBusy, Is.False, "The evaluation did not complete");
            Assert.That(strengthLabel.Text, Is.Empty);
            AssertReleased(form);
            Assert.That(guard.GetExceptions(), Is.Empty);
        }

        [Test]
        public void StrengthEvaluationCompletesOnTheUiThread()
        {
            BackgroundWorker worker = GetPrivateField<BackgroundWorker>(_passwordForm, "_strengthWorker");
            // The handler of the form is detached: on another thread it would create windows there, and
            // disposing the form could then hang the test run instead of failing this test.
            worker.RunWorkerCompleted -= typeof(FrmPassword)
                .GetMethod("StrengthWorker_RunWorkerCompleted", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate<RunWorkerCompletedEventHandler>(_passwordForm);
            int? completionThread = null;
            worker.RunWorkerCompleted += (_, _) => completionThread = Environment.CurrentManagedThreadId;

            _passwordForm.FindControl<TextBox>("txtPassword").Text = "password";
            PumpMessagesUntil(() => completionThread.HasValue, TimeSpan.FromSeconds(5));

            Assert.That(completionThread, Is.EqualTo(Environment.CurrentManagedThreadId),
                "The evaluation did not complete on the UI thread, so updating the form can overlap with disposing it");
        }

        private static IEnumerable<Control> Descendants(Control parent) =>
            parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

        private static T GetPrivateField<T>(FrmPassword form, string name) =>
            (T)typeof(FrmPassword).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);

        private static void PumpMessagesUntil(Func<bool> done, TimeSpan limit)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            while (!done() && stopwatch.Elapsed < limit)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        private static void WaitForStrengthLabel(Label strengthLabel)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            while (string.IsNullOrEmpty(strengthLabel.Text) && stopwatch.Elapsed < TimeSpan.FromSeconds(5))
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        [Test]
        public void ExistingPasswordDoesNotShowStrength()
        {
            using FrmPassword existingPasswordForm = CreateWatchedForm(newPasswordMode: false);
            existingPasswordForm.Show();

            existingPasswordForm.FindControl<TextBox>("txtPassword").Text = "password";

            Assert.That(existingPasswordForm.FindControl<Label>("lblStrength").Visible, Is.False);
        }

        [Test]
        public void PasswordFieldHasAutofocus()
        {
            // Find the password textbox control
            TextBox passwordTextBox = _passwordForm.FindControl<TextBox>("txtPassword");
            
            // Verify that the password field has focus when the form is loaded
            Assert.That(passwordTextBox.Focused, Is.True, "Password field should have autofocus when form loads");
        }

        [Test]
        public void GetKey_UsesProvidedOwnerWindow()
        {
            using Form ownerForm = new();
            ownerForm.Show();

            using FrmPassword passwordForm = CreateWatchedForm();
            Form capturedOwner = null;
            passwordForm.Shown += (_, _) =>
            {
                capturedOwner = passwordForm.Owner;
                passwordForm.DialogResult = DialogResult.Cancel;
                passwordForm.Close();
            };

            _ = passwordForm.GetKey(ownerForm);

            Assert.That(capturedOwner, Is.SameAs(ownerForm));
        }

        // NUnit's synchronization context runs posted callbacks on the thread pool. An application has the
        // Windows Forms context instead: BackgroundWorker completions then run on the UI thread and cannot
        // overlap with disposing the form. A message loop that ends removes an automatically installed
        // context, therefore automatic installation is off while this one is in place.
        private sealed class UiThreadSynchronizationContextScope : IDisposable
        {
            private readonly SynchronizationContext _previous = SynchronizationContext.Current;
            private readonly bool _previousAutoInstall = WindowsFormsSynchronizationContext.AutoInstall;

            public UiThreadSynchronizationContextScope()
            {
                WindowsFormsSynchronizationContext.AutoInstall = false;
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            }

            public void Dispose()
            {
                SynchronizationContext.SetSynchronizationContext(_previous);
                WindowsFormsSynchronizationContext.AutoInstall = _previousAutoInstall;
            }
        }
    }
}