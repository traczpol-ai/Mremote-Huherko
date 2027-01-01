using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.UI.Forms;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Forms;

[Apartment(ApartmentState.STA)]
public class FrmExportTests
{
    private FrmExport _form;
    private int _questions;
    private bool _answer;

    [SetUp]
    public void SetUp()
    {
        _questions = 0;
        _form = new FrmExport();
        _form.ConfirmReadablePasswords = () =>
        {
            _questions++;
            return _answer;
        };
        _form.Show();
        _form.FileName = "export";
    }

    [TearDown]
    public void TearDown() => _form.Dispose();

    [Test]
    public void PasswordsAreNotExportedUnlessTheUserAsksForThem()
    {
        Assert.That(_form.IncludePassword, Is.False);
        Assert.That(_form.IncludeUsername, Is.True);
    }

    [TestCase(SaveFormat.mRCSV, true, true, 1, DialogResult.OK)]
    [TestCase(SaveFormat.mRCSV, true, false, 1, DialogResult.None)]
    [TestCase(SaveFormat.mRCSV, false, false, 0, DialogResult.OK)]
    [TestCase(SaveFormat.mRXML, true, false, 0, DialogResult.OK)]
    public void OnlyReadablePasswordsNeedAnotherConfirmation(SaveFormat format, bool passwords, bool answer, int questions, DialogResult result)
    {
        _answer = answer;
        _form.SaveFormat = format;
        _form.IncludePassword = passwords;

        ((Button)_form.Controls.Find("btnOK", true).Single()).PerformClick();

        Assert.That(_questions, Is.EqualTo(questions));
        Assert.That(_form.DialogResult, Is.EqualTo(result));
    }
}
