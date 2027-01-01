using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.Connection;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

// Outside any namespace, so it runs once before every test in the assembly.
[SetUpFixture]
public class TestRunSetup
{
    // As the application does at startup. Visual styles only take effect when they are enabled
    // before the first control is created, and the text box cue banner needs them, so this
    // cannot wait for whichever test happens to create a form first.
    [OneTimeSetUp]
    public void EnableVisualStyles()
    {
        Application.EnableVisualStyles();
    }

    // A window would wait for an answer until the run is stopped.
    [OneTimeSetUp]
    public void AnswerNoQuestionsAboutChangedFiles()
    {
        ConnectionListTrust.AskForList = name => throw new InvalidOperationException($"The test did not expect that {name} was changed.");
        ConnectionListTrust.AskForDatabase = (title, _) => throw new InvalidOperationException($"The test did not expect this: {title}");
        ConnectionListTrust.AskForImport = ConnectionListTrust.AskForList;
        ConnectionListTrust.AskForConnection = text => throw new InvalidOperationException($"The test did not expect a question: {text}");
    }

    // Records only: neither handler marks an exception as handled or observed.
    [OneTimeSetUp]
    public void RecordProcessWideExceptions()
    {
        if (!UiTestDiagnostics.Enabled)
            return;

        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        UiTestDiagnostics.Write("RunStarted", $"UserInteractive: {SystemInformation.UserInteractive}");
    }

    [OneTimeTearDown]
    public void StopRecordingProcessWideExceptions()
    {
        if (!UiTestDiagnostics.Enabled)
            return;

        // An unobserved task exception is only reported when its task is finalized.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
            UiTestDiagnostics.Write("OpenFormAfterRun", $"{form.GetType().FullName} '{form.Name}'");

        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        UiTestDiagnostics.Write("RunFinished", string.Empty);
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        UiTestDiagnostics.Write("UnhandledException", e.ExceptionObject.ToString());

    private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e) =>
        UiTestDiagnostics.Write("UnobservedTaskException", e.Exception.ToString());
}
