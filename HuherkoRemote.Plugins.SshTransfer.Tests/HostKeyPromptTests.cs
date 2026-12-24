using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>The dialog is inspected without being shown.</summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class HostKeyPromptTests
{
    private HostPublicKey _saved;
    private HostPublicKey _presented;
    private HostEndpoint _server;

    [SetUp]
    public void SetUp()
    {
        _saved = TestData.Key(TestData.Ed25519Blob(1));
        _presented = TestData.Key(TestData.Ed25519Blob(2));
        _server = TestData.Endpoint("server.example.com", 2222);
    }

    [Test]
    public void NewKeyDialogShowsTheServerAndFingerprint()
    {
        using HostKeyDialog dialog = Dialog(null);

        List<string> texts = Texts(dialog);

        Assert.That(texts, Does.Contain("server.example.com")
            .And.Contain("2222")
            .And.Contain("NEW")
            .And.Contain("ssh-ed25519")
            .And.Contain(_presented.Fingerprint));
    }

    [Test]
    public void ChangedKeyDialogShowsOldAndNewFingerprint()
    {
        using HostKeyDialog dialog = Dialog(_saved);

        List<string> texts = Texts(dialog);

        Assert.Multiple(() =>
        {
            Assert.That(texts, Does.Contain("CHANGED").And.Contain(_saved.Fingerprint).And.Contain(_presented.Fingerprint));
            Assert.That(dialog.Text, Does.StartWith("WARNING"));
        });
    }

    [Test]
    public void CancelIsTheDefaultAnswer([Values(false, true)] bool changed)
    {
        using HostKeyDialog dialog = Dialog(changed ? _saved : null);

        Assert.Multiple(() =>
        {
            Assert.That(dialog.AcceptButton, Is.SameAs(dialog.DismissButton));
            Assert.That(dialog.CancelButton, Is.SameAs(dialog.DismissButton));
            Assert.That(dialog.DismissButton.DialogResult, Is.EqualTo(DialogResult.Cancel));
            Assert.That(dialog.TrustButton.DialogResult, Is.EqualTo(DialogResult.Yes));
        });
    }

    [Test]
    public void NewKeyNeedsNoCheckBox()
    {
        using HostKeyDialog dialog = Dialog(null);

        Assert.Multiple(() =>
        {
            Assert.That(dialog.VerificationCheckBox, Is.Null);
            Assert.That(dialog.TrustButton.Enabled, Is.True);
        });
    }

    [Test]
    public void ReplacingAKeyNeedsADeliberateConfirmation()
    {
        using HostKeyDialog dialog = Dialog(_saved);

        Assert.That(dialog.TrustButton.Enabled, Is.False);
        Assert.That(dialog.VerificationCheckBox.Checked, Is.False);

        dialog.VerificationCheckBox.Checked = true;
        Assert.That(dialog.TrustButton.Enabled, Is.True);

        dialog.VerificationCheckBox.Checked = false;
        Assert.That(dialog.TrustButton.Enabled, Is.False);
    }

    [Test]
    public void PromptWithoutAWindowAnswersNoInteractiveUi()
    {
        using Control owner = new();
        WinFormsHostKeyPrompt prompt = new(owner, (_, fallback) => fallback);

        Assert.That(prompt.Confirm(Request(null), CancellationToken.None), Is.EqualTo(HostKeyDecision.NoInteractiveUi));
    }

    [Test]
    public void PromptForADisposedControlAnswersNoInteractiveUi()
    {
        Control owner = new();
        owner.Dispose();
        WinFormsHostKeyPrompt prompt = new(owner, (_, fallback) => fallback);

        Assert.That(prompt.Confirm(Request(null), CancellationToken.None), Is.EqualTo(HostKeyDecision.NoInteractiveUi));
    }

    [Test]
    public void PromptInANonInteractiveSessionAnswersNoInteractiveUi()
    {
        using Control owner = new();
        _ = owner.Handle;
        WinFormsHostKeyPrompt prompt = new(owner, (_, fallback) => fallback, () => false);

        Assert.That(prompt.Confirm(Request(null), CancellationToken.None), Is.EqualTo(HostKeyDecision.NoInteractiveUi));
    }

    [Test]
    public void CancelledPromptDoesNotShowADialog()
    {
        using Control owner = new();
        _ = owner.Handle;
        WinFormsHostKeyPrompt prompt = new(owner, (_, fallback) => fallback, () => true);

        Assert.That(prompt.Confirm(Request(null), new CancellationToken(true)), Is.EqualTo(HostKeyDecision.Reject));
    }

    [Test]
    public void UnansweredDecisionIsARejection()
    {
        Assert.That(default(HostKeyDecision) == HostKeyDecision.Reject, Is.True);
    }

    private HostKeyPromptRequest Request(HostPublicKey known) => new(_server, _presented, known);

    private HostKeyDialog Dialog(HostPublicKey known) => new(Request(known), (_, fallback) => fallback);

    private static List<string> Texts(Control control) =>
        control.Controls.Cast<Control>().SelectMany(child => Texts(child).Prepend(child.Text)).ToList();
}
