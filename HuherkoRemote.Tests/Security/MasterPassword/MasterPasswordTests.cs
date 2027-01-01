using System;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Tests.Config.Connections;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Security.MasterPassword;

/// <summary>Opens and saves connections files as the application does, with answers in the place of the user.</summary>
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class MasterPasswordTests
{
    private const string Password = "Główne hasło";

    private SettingsSnapshot _settings;
    private bool _wasLoaded;
    private string _folder;
    private string _file;
    private FakeMasterPasswordWindows _windows;
    private FakeWindowsHello _hello;
    private bool _isDpapiEnforced;
    private MasterPasswordGate _gate;
    private ConnectionsService _service;

    [SetUp]
    public void SetUp()
    {
        _settings = new SettingsSnapshot();
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        OptionsSecurityPage.Default.UseDpapiProtection = false;
        OptionsSecurityPage.Default.UseWindowsHello = true;
        // Other tests leave copies here that nobody was told about.
        OptionsBackupPage.Default.PendingFormatCopyNotice = "";
        _folder = Directory.CreateTempSubdirectory("huherko-master-password-").FullName;
        _file = Path.Combine(_folder, "confCons.xml");
        _windows = new FakeMasterPasswordWindows();
        _hello = new FakeWindowsHello { IsAvailable = false };
        _isDpapiEnforced = false;
        Restart();
    }

    [TearDown]
    public void TearDown()
    {
        _settings.Dispose();
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
        foreach (string file in Directory.GetFiles(_folder)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_folder, true);
    }

    // As version 2.9 of the original program and as 3.0 of this one leave it.
    [Test]
    public void AFileWithoutAMasterPasswordGetsOneAndKeepsItsConnections([Values] bool isOldFormat)
    {
        MakeFileWithoutPassword(isOldFormat);
        byte[] before = File.ReadAllBytes(_file);
        _windows.Typed.Enqueue(Password);

        Open();

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "new", "protected" }));
        SyntheticConnections.AssertSameAsBuilt(_service.ConnectionTreeModel);
        Assert.That(File.ReadAllBytes(_windows.Copy), Is.EqualTo(before));
        Assert.That(Path.GetFileName(_windows.Copy), Is.EqualTo(isOldFormat ? "confCons.xml.v2.9.bak" : "confCons.xml.v3.0.bak"));
        Assert.That(FormatCopyNotice.Take(), Is.Null, "told twice");
        AssertNeeds(Password);
        SyntheticConnections.AssertSameAsBuilt(Read(Password));

        // At the next start it is asked for.
        Restart();
        _windows.Typed.Enqueue(Password);
        Open();
        Assert.That(_windows.Shown, Is.EqualTo(new[] { "existing" }));
        SyntheticConnections.AssertSameAsBuilt(_service.ConnectionTreeModel);
    }

    [Test]
    public void WithoutAMasterPasswordTheListIsNotOpenedAndNotChanged()
    {
        MakeFileWithoutPassword(false);
        byte[] before = File.ReadAllBytes(_file);
        _windows.Typed.Enqueue(null);

        Assert.Throws<MasterPasswordRequiredException>(() => Open());

        Assert.That(_service.ConnectionTreeModel, Is.Null);
        Assert.That(_service.IsConnectionsFileLoaded, Is.False);
        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(before));
        Assert.That(Directory.GetFiles(_folder), Has.Length.EqualTo(1));
    }

    [Test]
    public void AnotherListThatIsOpenStaysOpen()
    {
        MakeFileWithoutPassword(false);
        string other = Path.Combine(_folder, "other.xml");
        _windows.Typed.Enqueue(Password);
        Assert.That(_service.NewConnectionsFile(other), Is.True);
        ConnectionTreeModel open = _service.ConnectionTreeModel;
        _windows.Typed.Enqueue(null);

        Assert.Throws<MasterPasswordRequiredException>(() => Open());

        Assert.That(_service.ConnectionTreeModel, Is.SameAs(open));
        Assert.That(_service.ConnectionFileName, Is.EqualTo(other));
        Assert.That(_service.IsConnectionsFileLoaded, Is.True);
    }

    [Test]
    public void TheDefaultPasswordIsRefused()
    {
        MakeFileWithoutPassword(false);
        _windows.Typed.Enqueue(new RootNodeInfo(RootNodeType.Connection).DefaultPassword);
        _windows.Typed.Enqueue(Password);

        Open();

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "new", "default refused", "new", "protected" }));
        AssertNeeds(Password);
    }

    [Test]
    public void TheCopyIsDeletedOnRequest()
    {
        MakeFileWithoutPassword(false);
        _windows.Typed.Enqueue(Password);
        _windows.DeletesCopy = true;

        Open();

        Assert.That(File.Exists(_windows.Copy), Is.False);
        SyntheticConnections.AssertSameAsBuilt(Read(Password));
    }

    [Test]
    public void ANewListHasAMasterPasswordFromTheStart()
    {
        _windows.Typed.Enqueue(Password);

        Assert.That(_service.NewConnectionsFile(_file), Is.True);

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "new list" }), "it is not asked for a second time");
        Assert.That(_service.ConnectionTreeModel, Is.Not.Null);
        AssertNeeds(Password);
    }

    [Test]
    public void ANewListIsNotMadeWithoutAMasterPassword()
    {
        _windows.Typed.Enqueue(null);

        Assert.That(_service.NewConnectionsFile(_file), Is.False);

        Assert.That(File.Exists(_file), Is.False);
    }

    [Test]
    public void NothingIsSavedUnderTheDefaultKey()
    {
        ConnectionTreeModel withoutPassword = SyntheticConnections.BuildModel();

        Assert.That(_service.SaveConnections(withoutPassword, false, new SaveFilter(), _file, true), Is.False);
        Assert.That(File.Exists(_file), Is.False);

        Assert.That(_service.SaveConnections(SyntheticConnections.BuildModel(Password), false, new SaveFilter(), _file, true), Is.True);
        AssertNeeds(Password);
    }

    [Test]
    public void AReadOnlyListIsOpenedWithAWarning()
    {
        MakeFileWithoutPassword(false);
        byte[] before = File.ReadAllBytes(_file);
        File.SetAttributes(_file, FileAttributes.ReadOnly);

        Open();
        Open();

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "read-only" }), "once");
        SyntheticConnections.AssertSameAsBuilt(_service.ConnectionTreeModel);
        _service.SaveConnections();
        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(before));
    }

    [Test]
    public void AFileThatCannotBeWrittenStaysAsItWas()
    {
        MakeFileWithoutPassword(false);
        byte[] before = File.ReadAllBytes(_file);
        _windows.Typed.Enqueue(Password);

        using (new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.Read))
            Open();

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "new", "not saved" }));
        SyntheticConnections.AssertSameAsBuilt(_service.ConnectionTreeModel);
        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(before));

        // The next save uses the master password.
        _service.SaveConnections();
        AssertNeeds(Password);
    }

    [Test]
    public void AFileProtectedWithDpapiGetsAMasterPassword()
    {
        OptionsSecurityPage.Default.UseDpapiProtection = true;
        MakeFileWithoutPassword(false);
        Assert.That(File.ReadAllText(_file), Does.Contain("KeyProtection=\"Dpapi\""));
        _windows.Typed.Enqueue(Password);

        Open();

        Assert.That(OptionsSecurityPage.Default.UseDpapiProtection, Is.False);
        AssertNeeds(Password);
        SyntheticConnections.AssertSameAsBuilt(Read(Password));
    }

    [Test]
    public void AnAdministratorCanChooseDpapiInstead()
    {
        _isDpapiEnforced = true;
        OptionsSecurityPage.Default.UseDpapiProtection = true;
        MakeFileWithoutPassword(false);

        Open();
        Assert.That(_service.SaveConnections(_service.ConnectionTreeModel, false, new SaveFilter(), _file), Is.True);

        Assert.That(_windows.Shown, Is.Empty);
        Assert.That(File.ReadAllText(_file), Does.Contain("KeyProtection=\"Dpapi\""));
    }

    [Test]
    public void TheMasterPasswordCanBeChangedButNotTurnedOff()
    {
        MakeProtectedFile();
        RootNodeInfo root = MasterPasswordGate.RootOf(_service.ConnectionTreeModel);

        root.Password = false;
        Assert.That((root.Password, root.PasswordString), Is.EqualTo((true, Password)));

        _windows.Typed.Enqueue(null);
        _gate.Change(root, _service.CurrentList);
        Assert.That(root.PasswordString, Is.EqualTo(Password));

        _windows.Typed.Enqueue("another");
        _gate.Change(root, _service.CurrentList);
        _service.SaveConnections();
        AssertNeeds("another");
    }

    [Test]
    public void WindowsHelloIsOfferedOnceAndThenUnlocks()
    {
        MakeProtectedFile();
        _hello.IsAvailable = true;
        _windows.HelloAnswer = HelloAnswer.Yes;
        Restart();
        _windows.Typed.Enqueue(Password);
        Open();
        Assert.That(_windows.Shown, Is.EqualTo(new[] { "existing", "hello" }));

        Restart();
        Open();

        Assert.That(_windows.Shown, Is.Empty);
        SyntheticConnections.AssertSameAsBuilt(_service.ConnectionTreeModel);
    }

    [Test]
    public void TheMasterPasswordAlwaysWorksInstead([Values] bool isAvailable)
    {
        MakeProtectedFile();
        _hello.IsAvailable = true;
        _gate.Hello.Enroll(_service.CurrentList, Password.ConvertToSecureString());
        _hello.IsAvailable = isAvailable;
        _hello.IsRefused = true;
        Restart();
        _windows.Typed.Enqueue(Password);

        Open();

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "existing" }));
        Assert.That(_gate.Hello.Has(_service.CurrentList), Is.True);
    }

    // The file was replaced, or another user changed the master password of a shared list.
    [Test]
    public void AnOutdatedEntryIsReplaced()
    {
        MakeProtectedFile();
        _hello.IsAvailable = true;
        _gate.Hello.Enroll(_service.CurrentList, "former".ConvertToSecureString());
        _windows.HelloAnswer = HelloAnswer.Yes;
        Restart();
        _windows.Typed.Enqueue(Password);

        Open();

        Assert.That(_windows.Shown, Is.EqualTo(new[] { "existing", "hello" }));
        Assert.That(_gate.Hello.Unlock(_service.CurrentList)?.ConvertToUnsecureString(), Is.EqualTo(Password));
    }

    [Test]
    public void WhoeverDoesNotWantWindowsHelloIsNotAskedAgain()
    {
        MakeProtectedFile();
        _hello.IsAvailable = true;
        _windows.HelloAnswer = HelloAnswer.Never;
        for (int start = 0; start < 2; start++)
        {
            Restart();
            _windows.Typed.Enqueue(Password);
            Open();
            Assert.That(_windows.Shown, start == 0 ? Is.EqualTo(new[] { "existing", "hello" }) : Is.EqualTo(new[] { "existing" }));
        }

        Assert.That(_hello.Checks, Is.Zero);
    }

    private void MakeFileWithoutPassword(bool isOldFormat)
    {
        if (isOldFormat) File.Copy(Path.Combine(SyntheticConnections.Fixtures29Directory(), "confCons_v2_9.xml"), _file);
        else new XmlConnectionsSaver(_file, new SaveFilter()).Save(SyntheticConnections.BuildModel());
    }

    private void MakeProtectedFile()
    {
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(SyntheticConnections.BuildModel(Password));
        _windows.Typed.Enqueue(Password);
        Open();
    }

    /// <summary>The program starts anew.</summary>
    private void Restart()
    {
        _windows.Shown.Clear();
        _gate = new MasterPasswordGate(_windows, new HelloUnlock(_hello, Path.Combine(_folder, "hello.json")), () => _isDpapiEnforced);
        _service = new ConnectionsService(PuttySessionsManager.Instance) { MasterPassword = _gate };
    }

    // As an import, so that the PuTTY sessions of the machine stay out of the tree.
    private void Open() => _service.LoadConnections(false, true, _file);

    private void AssertNeeds(string password)
    {
        Assert.That(new XmlConnectionsDeserializer().Deserialize(File.ReadAllText(_file), true), Is.Null, "opened without a password");
        Assert.That(Read(password), Is.Not.Null);
    }

    private ConnectionTreeModel Read(string password) => new XmlConnectionsDeserializer(() => password.ConvertToSecureString()).Deserialize(File.ReadAllText(_file), true);
}
