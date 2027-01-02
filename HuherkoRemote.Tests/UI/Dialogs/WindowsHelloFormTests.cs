using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.Security.MasterPassword.WindowsRuntime;
using HuherkoRemote.UI.Dialogs;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Dialogs;

[Apartment(ApartmentState.STA)]
public class WindowsHelloFormTests
{
    [Test]
    public void TheResultClosesTheWindow()
    {
        string result = WindowsHelloForm.Run(async _ =>
        {
            await Task.Delay(50);
            return "signed";
        });

        Assert.That(result, Is.EqualTo("signed"));
        Assert.That(Application.OpenForms.OfType<WindowsHelloForm>(), Is.Empty);
    }

    [Test]
    public void TheButtonCancelsAndGivesNoResult()
    {
        bool isCancelled = false;

        string result = WindowsHelloForm.Run(async cancellation =>
        {
            WindowsHelloForm form = Application.OpenForms.OfType<WindowsHelloForm>().Single();
            form.BeginInvoke(() => ((Button)form.Controls.Find("btnUsePassword", true).Single()).PerformClick());
            cancellation.Register(() => isCancelled = true);
            await Task.Delay(TimeSpan.FromSeconds(60), cancellation);
            return "signed";
        });

        Assert.That(result, Is.Null);
        Assert.That(isCancelled, Is.True);
    }

    [Test]
    public void AnErrorClosesTheWindowAndIsPassedOn() =>
        Assert.That(() => WindowsHelloForm.Run<string>(_ => throw new InvalidOperationException("made up")), Throws.InvalidOperationException.With.Message.EqualTo("made up"));

    // The same way as when the program is unlocked: started on the thread of the window, which shows messages meanwhile.
    [Test]
    public void WindowsAnswersWhileTheWindowIsShown()
    {
        int thread = Environment.CurrentManagedThreadId, threadAfterwards = 0;

        string result = WindowsHelloForm.Run(async cancellation =>
        {
            (KeyCredentialStatus status, _) = await KeyCredentials.OpenAsync($"HuherkoRemote.Tests.{Guid.NewGuid():N}", cancellation);
            threadAfterwards = Environment.CurrentManagedThreadId;
            return status.ToString();
        });

        Assert.That(Enum.GetNames<KeyCredentialStatus>(), Does.Contain(result));
        Assert.That(threadAfterwards, Is.EqualTo(thread));
    }
}
