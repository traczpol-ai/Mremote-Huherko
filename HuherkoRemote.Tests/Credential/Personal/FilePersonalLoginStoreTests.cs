using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Credential.Personal;

/// <summary>The logins of the user stay on the computer, encrypted for the Windows account.</summary>
[NonParallelizable]
public class FilePersonalLoginStoreTests
{
    private static readonly PersonalLoginKey Key = new("database", "connection", PersonalLoginKind.Server);

    private PersonalLoginsSandbox _sandbox;
    private FilePersonalLoginStore _store;

    [SetUp]
    public void SetUp()
    {
        Runtime.MessageCollector.ClearMessages();
        _sandbox = new PersonalLoginsSandbox();
        _store = _sandbox.NewStore();
    }

    [TearDown]
    public void TearDown()
    {
        _sandbox.Dispose();
        Runtime.MessageCollector.ClearMessages();
    }

    [Test]
    public void ALoginIsFoundAgainByAnotherWindowOfTheProgram()
    {
        _store.Save(Key, Login("użytkownik", "hasło ąę€", "c|host:22"));

        StoredLogin found = _sandbox.NewStore().Find(Key);

        Assert.That((found.Login.Username, found.Login.Domain, found.Login.Password), Is.EqualTo(("użytkownik", "DOMAIN", "hasło ąę€")));
        Assert.That(found.Approvals, Is.EqualTo(new[] { "c|host:22" }));
    }

    [Test]
    public void TheFileShowsNothingOfTheLogin()
    {
        _store.Save(Key, Login("someone", "synthetic-secret", "c|host.example:22"));

        string file = File.ReadAllText(_sandbox.File);

        foreach (string text in new[] { "someone", "synthetic-secret", "DOMAIN", "host.example", Key.NodeId })
            Assert.That(file, Does.Not.Contain(text));
    }

    [Test]
    public void LoginsAreKeptApartByDatabaseConnectionAndKind()
    {
        PersonalLoginKey[] keys = [Key, Key with { DatabaseId = "other" }, Key with { NodeId = "other" }, Key with { Kind = PersonalLoginKind.Gateway }];
        foreach (PersonalLoginKey key in keys) _store.Save(key, Login(key.ToString(), ""));

        Assert.That(keys.Select(key => _store.Find(key).Login.Username), Is.EqualTo(keys.Select(key => key.ToString())));
        Assert.That(_store.Remove(Key), Is.True);
        Assert.That(_store.Remove(Key), Is.False);
        Assert.That(keys.Select(key => _store.Find(key) == null), Is.EqualTo(new[] { true, false, false, false }));
    }

    [Test]
    public void OnlyLoginsOfTheSameDatabaseAreForgottenWithTheirConnections()
    {
        _store.Save(Key, Login("deleted", ""));
        _store.Save(Key with { NodeId = "kept" }, Login("kept", ""));
        _store.Save(Key with { DatabaseId = "other" }, Login("other", ""));

        _store.RemoveMissing(Key.DatabaseId, new HashSet<string> { "kept" });

        Assert.That(_store.Find(Key), Is.Null);
        Assert.That(_store.Find(Key with { NodeId = "kept" }), Is.Not.Null);
        Assert.That(_store.Find(Key with { DatabaseId = "other" }), Is.Not.Null);
    }

    // Such as a file that was copied from another computer.
    [TestCase("damaged")]
    [TestCase("""{"Version":1,"Data":"AAAA"}""")]
    [TestCase("""{"Version":2,"Data":""}""")]
    [TestCase("null")]
    public void AnUnreadableFileIsReportedOnceAndKept(string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_sandbox.File)!);
        File.WriteAllText(_sandbox.File, contents);

        Assert.That(_store.Find(Key), Is.Null);
        Assert.That(_store.Find(Key), Is.Null);
        Assert.That(File.ReadAllText(_sandbox.File), Is.EqualTo(contents));
        Assert.That(() => Runtime.MessageCollector.Messages.Count(message => message.Text.Contains(_sandbox.File)), Is.EqualTo(1));

        _store.Save(Key, Login("again", ""));

        Assert.That(_store.Find(Key).Login.Username, Is.EqualTo("again"));
        string kept = Directory.GetFiles(Path.GetDirectoryName(_sandbox.File)!, "*.unreadable-*").Single();
        Assert.That(File.ReadAllText(kept), Is.EqualTo(contents));
    }

    [Test]
    public void ChangesAtTheSameTimeAreAllKept()
    {
        Parallel.For(0, 20, i => _sandbox.NewStore().Save(Key with { NodeId = $"node {i}" }, Login($"user {i}", "")));

        Assert.That(Enumerable.Range(0, 20).Select(i => _store.Find(Key with { NodeId = $"node {i}" })?.Login.Username),
                    Is.EqualTo(Enumerable.Range(0, 20).Select(i => $"user {i}")));
    }

    [Test]
    public void TheTextOfALoginHasNoPassword()
    {
        PersonalLogin login = new("user", "DOMAIN", "synthetic-secret");

        Assert.That(login.DisplayName, Is.EqualTo(@"DOMAIN\user"));
        Assert.That($"{login} {new LoginAnswer(login, true)} {new SessionLogin(login, "host", false)}", Does.Not.Contain("synthetic-secret"));
    }

    private static StoredLogin Login(string username, string password, params string[] approvals) =>
        new(new PersonalLogin(username, "DOMAIN", password), approvals);
}
