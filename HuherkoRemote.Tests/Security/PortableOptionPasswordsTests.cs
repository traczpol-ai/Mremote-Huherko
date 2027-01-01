using System;
using System.IO;
using System.Linq;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.Security.MasterPassword;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Security;

/// <summary>The passwords in the options of the portable edition, across starts of the program and different lists.</summary>
[NonParallelizable]
public class PortableOptionPasswordsTests
{
    private const string List = "Główne hasło";
    private const string OtherList = "Inne hasło";
    private const string Password = "MySecret! ąę";

    private SettingsSnapshot _settings;
    private Func<bool> _isPortable;
    private MessageCollector _messages;

    [SetUp]
    public void SetUp()
    {
        _settings = new SettingsSnapshot();
        _isPortable = OptionPasswords.IsPortable;
        OptionPasswords.IsPortable = () => true;
        OptionsDBsPage.Default.SQLPass = "";
        OptionsUpdatesPage.Default.UpdateProxyAuthPass = "";
        OptionsCredentialsPage.Default.DefaultPassword = "";
        OptionsSecurityPage.Default.OptionPasswordKeys = "";
        Start();
    }

    [TearDown]
    public void TearDown()
    {
        OptionPasswords.IsPortable = _isPortable;
        _settings.Dispose();
        OptionPasswords.ForgetSession();
    }

    [Test]
    public void APasswordComesBackOnlyWithTheMasterPassword()
    {
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));

        Start();
        Assert.That(OptionPasswords.IsLocked(Sql), Is.True);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.Empty);
        Assert.That(() => new LegacyRijndaelCryptographyProvider().Decrypt(Sql, Runtime.EncryptionKey), Throws.InstanceOf<EncryptionException>());

        OpenList(List);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
    }

    [Test]
    public void TheKeysAreNotReadableInTheSettings()
    {
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);

        string stored = OptionsSecurityPage.Default.OptionPasswordKeys;
        Assert.That(stored, Does.Contain("600000").And.Not.Contain(List));
        Assert.That(Sql, Does.Not.Contain(Password));
    }

    // Saved by an earlier version, under the public key
    [Test]
    public void EarlierPasswordsAreMovedWithoutLoss()
    {
        LegacyRijndaelCryptographyProvider legacy = new();
        Sql = legacy.Encrypt("one", Runtime.EncryptionKey);
        OptionsUpdatesPage.Default.UpdateProxyAuthPass = legacy.Encrypt("two", Runtime.EncryptionKey);
        OptionsCredentialsPage.Default.DefaultPassword = legacy.Encrypt("three", Runtime.EncryptionKey);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo("one"), "still readable before a list is open");

        OpenList(List);
        Start();
        OpenList(List);

        string[] stored = [Sql, OptionsUpdatesPage.Default.UpdateProxyAuthPass, OptionsCredentialsPage.Default.DefaultPassword];
        Assert.That(stored, Is.All.StartsWith("master:"));
        Assert.That(stored.Select(OptionPasswords.Unprotect), Is.EqualTo(new[] { "one", "two", "three" }));
        Assert.That(_messages.Messages, Is.Empty);
    }

    [Test]
    public void AfterAChangeOnlyTheNewMasterPasswordOpensThem()
    {
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);
        OptionPasswords.ChangeMasterPassword(Secure(List), Secure(OtherList));

        // The list could not be saved: the former one still has to work.
        string keys = OptionsSecurityPage.Default.OptionPasswordKeys;
        Start();
        OpenList(List);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));

        OptionsSecurityPage.Default.OptionPasswordKeys = keys;
        Start();
        OpenList(OtherList);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));

        Start();
        Assert.That(OptionPasswords.Unlock(Sql, Secure(List)), Is.False);
    }

    [Test]
    public void AListOpenedInTheSameSessionOpensThemToo()
    {
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);
        OpenList(OtherList);

        Start();
        OpenList(OtherList);

        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
    }

    [Test]
    public void AnotherListNeitherReadsNorDeletesThem()
    {
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);

        Start();
        OpenList(OtherList);
        Assert.That(_messages.Messages.Single().Text, Is.EqualTo(Language.OptionPasswordsOfAnotherList));
        Assert.That(OptionPasswords.Unprotect(Sql), Is.Empty);
        // A page that shows no password is saved.
        Assert.That(OptionPasswords.Protect("", Sql), Is.EqualTo(Sql));
        OptionsUpdatesPage.Default.UpdateProxyAuthPass = OptionPasswords.Protect("proxy");

        // Each list its own, and both after both were open.
        Start();
        OpenList(List);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
        OpenList(OtherList);
        Assert.That(OptionPasswords.Unprotect(OptionsUpdatesPage.Default.UpdateProxyAuthPass), Is.EqualTo("proxy"));
        Start();
        OpenList(List);
        Assert.That(OptionPasswords.Unprotect(OptionsUpdatesPage.Default.UpdateProxyAuthPass), Is.EqualTo("proxy"));
    }

    [Test]
    public void WithoutAListAPasswordIsOnlyKeptInMemory()
    {
        Sql = OptionPasswords.Protect(Password);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
        Assert.That(Sql, Does.Not.Contain(Password));
        string token = Sql;

        OpenList(List);
        Assert.That(Sql, Does.StartWith("master:"));
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));

        Start();
        Assert.That(OptionPasswords.Unprotect(token), Is.Empty);
    }

    [Test]
    public void ADeletedPasswordIsDeleted()
    {
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);

        Assert.That(OptionPasswords.Protect("", Sql), Is.Empty);
    }

    [TestCase("not json")]
    [TestCase("{}")]
    [TestCase("{\"Salt\":\"AAAA\",\"Iterations\":1,\"Entries\":[]}")]
    public void DamagedKeysDoNotStopTheProgram(string keys)
    {
        Sql = "master:0123456789ABCDEF:AAAA";
        OptionsSecurityPage.Default.OptionPasswordKeys = keys;

        OpenList(List);

        Assert.That(OptionPasswords.Unprotect(Sql), Is.Empty);
        Assert.That(OptionPasswords.Unprotect(OptionPasswords.Protect(Password)), Is.EqualTo(Password));
        Assert.That(OptionsSecurityPage.Default.OptionPasswordKeys, Does.Contain("600000"));
    }

    // The login of the database is needed before its list can be loaded.
    [Test]
    public void TheMasterPasswordIsAskedForBeforeTheDatabaseIsOpened()
    {
        (FakeMasterPasswordWindows windows, MasterPasswordGate gate, ConnectionListIdentity list) = LockedDatabase();
        windows.Typed.Enqueue("wrong");
        windows.Typed.Enqueue(List);

        SecureString typed = gate.UnlockDatabaseLogin(list);

        Assert.That(typed.ConvertToUnsecureString(), Is.EqualTo(List), "is used for the list too");
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
        Assert.That(windows.Shown, Is.EqualTo(new[] { "existing", "existing" }));
        Assert.That(gate.UnlockDatabaseLogin(list), Is.Null, "nobody is asked again");
    }

    [Test]
    public void TheLoginIsAskedForIfTheMasterPasswordWasChangedElsewhere()
    {
        (FakeMasterPasswordWindows windows, MasterPasswordGate gate, ConnectionListIdentity list) = LockedDatabase();
        foreach (string answer in new[] { OtherList, null, Password }) windows.Typed.Enqueue(answer);

        Assert.That(gate.UnlockDatabaseLogin(list), Is.Null);
        Assert.That(windows.Shown.Last(), Is.EqualTo("login"));
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
        OpenList(OtherList);

        Start();
        OpenList(OtherList);
        Assert.That(OptionPasswords.Unprotect(Sql), Is.EqualTo(Password));
    }

    [Test]
    public void WithoutAnAnswerTheDatabaseIsNotOpened()
    {
        (FakeMasterPasswordWindows windows, MasterPasswordGate gate, ConnectionListIdentity list) = LockedDatabase();
        string stored = Sql;
        windows.Typed.Enqueue(null);
        windows.Typed.Enqueue(null);

        Assert.Throws<MasterPasswordRequiredException>(() => gate.UnlockDatabaseLogin(list));
        Assert.That(Sql, Is.EqualTo(stored));
    }

    private (FakeMasterPasswordWindows, MasterPasswordGate, ConnectionListIdentity) LockedDatabase()
    {
        OptionsDBsPage.Default.SQLUser = "login";
        OpenList(List);
        Sql = OptionPasswords.Protect(Password);
        Start();
        FakeMasterPasswordWindows windows = new();
        HelloUnlock hello = new(new FakeWindowsHello { IsAvailable = false }, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        return (windows, new MasterPasswordGate(windows, hello, () => false), ConnectionListIdentity.ForDatabase());
    }

    private static string Sql
    {
        get => OptionsDBsPage.Default.SQLPass;
        set => OptionsDBsPage.Default.SQLPass = value;
    }

    private void Start()
    {
        OptionPasswords.ForgetSession();
        _messages = new MessageCollector();
    }

    private void OpenList(string masterPassword) => OptionPasswords.UseMasterPassword(Secure(masterPassword), _messages);

    private static SecureString Secure(string text) => text.ConvertToSecureString();
}
