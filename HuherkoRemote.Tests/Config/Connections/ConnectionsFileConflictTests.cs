using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>Two programs with the same connections file. Each of them is a service of its own.</summary>
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class ConnectionsFileConflictTests
{
    private const string Password = "Synthetic-Conflict-Password";

    private SettingsSnapshot _settings;
    private bool _wasLoaded;
    private string _folder;
    private string _file;
    private int _questions;
    private ConnectionsService _mine;
    private ConnectionsService _other;

    [SetUp]
    public void SetUp()
    {
        _settings = new SettingsSnapshot();
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        OptionsSecurityPage.Default.UseDpapiProtection = false;
        OptionsBackupPage.Default.BackupFileKeepCount = 0;
        OptionsBackupPage.Default.PendingOwnVersionNotice = "";
        _folder = Directory.CreateTempSubdirectory("huherko-conflict-").FullName;
        _file = Path.Combine(_folder, "confCons.xml");
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(SyntheticConnections.BuildModel());
        _questions = 0;
        _mine = Open();
        _mine.FileConflict += (_, _) => _questions++;
        _other = Open();
    }

    [TearDown]
    public void TearDown()
    {
        _settings.Dispose();
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
        Directory.Delete(_folder, true);
    }

    [Test]
    public void AChangeOfAnotherProgramIsNotOverwritten()
    {
        Rename(_other, "theirs");
        Assert.That(_other.SaveConnections(), Is.True);
        byte[] theirs = File.ReadAllBytes(_file);

        Rename(_mine, "mine");
        Assert.That(_mine.SaveConnections(), Is.False);

        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(theirs));
        Assert.That(_mine.HasFileConflict, Is.True);
        Assert.That(_mine.UnsavedChanges.Exist, Is.True);
        Assert.That(_questions, Is.EqualTo(1));
    }

    // Each edit and each tick of the timer saves. Only the user's own command asks again.
    [Test]
    public void SavesThatNobodyWaitsForAskOnceForEachForeignVersion()
    {
        SaveOther("theirs");
        Rename(_mine, "mine");
        for (int i = 0; i < 3; i++) _mine.SaveConnections(ConnectionsSaveReason.Edit);
        _mine.SaveConnections(ConnectionsSaveReason.Save | ConnectionsSaveReason.Timer);
        Assert.That(_questions, Is.EqualTo(1));

        SaveOther("theirs again");
        _mine.SaveConnections(ConnectionsSaveReason.Edit);
        _mine.SaveConnections(ConnectionsSaveReason.Edit);
        Assert.That(_questions, Is.EqualTo(2));

        _mine.SaveConnections();
        Assert.That(_questions, Is.EqualTo(3));
    }

    [Test]
    public void MyVersionIsKeptAndTheOtherOneOpened()
    {
        MakeConflict();

        _mine.ResolveFileConflict(ConnectionsFileConflictAnswer.KeepCopyAndReload);

        Assert.That(NamesIn(_mine.ConnectionTreeModel), Does.Contain("theirs").And.Not.Contain("mine"));
        Assert.That(NamesIn(Read(Copy())), Does.Contain("mine").And.Not.Contain("theirs"));
        AssertSavesAgain();
    }

    [Test]
    public void TheOtherVersionIsOpenedWithoutMine()
    {
        MakeConflict();

        _mine.ResolveFileConflict(ConnectionsFileConflictAnswer.Reload);

        Assert.That(NamesIn(_mine.ConnectionTreeModel), Does.Contain("theirs"));
        Assert.That(Copies(), Is.Empty);
        AssertSavesAgain();
    }

    [Test]
    public void MyVersionReplacesTheOtherOneWhichIsKept()
    {
        MakeConflict();
        byte[] theirs = File.ReadAllBytes(_file);

        _mine.ResolveFileConflict(ConnectionsFileConflictAnswer.Overwrite);

        Assert.That(NamesIn(Read(_file)), Does.Contain("mine"));
        Assert.That(File.ReadAllBytes(Copy()), Is.EqualTo(theirs));
        AssertSavesAgain();
    }

    [Test]
    public void WithoutADecisionNothingIsWritten()
    {
        MakeConflict();
        byte[] theirs = File.ReadAllBytes(_file);

        _mine.ResolveFileConflict(ConnectionsFileConflictAnswer.Later);

        Assert.That(File.ReadAllBytes(_file), Is.EqualTo(theirs));
        Assert.That(Copies(), Is.Empty);
        Assert.That(_mine.HasFileConflict, Is.True);
    }

    [Test]
    public void AtExitMyVersionIsKeptWithoutAQuestion()
    {
        SaveOther("theirs");
        Rename(_mine, "mine");

        _mine.SaveConnections(ConnectionsSaveReason.Exit);
        _mine.KeepOwnVersionAtExit();

        Assert.That(_questions, Is.Zero);
        Assert.That(NamesIn(Read(_file)), Does.Contain("theirs"));
        Assert.That(NamesIn(Read(Copy())), Does.Contain("mine"));
        Assert.That(OwnVersionNotice.Take(), Does.Contain(Copy()));
        Assert.That(OwnVersionNotice.Take(), Is.Null);
    }

    [Test]
    public void AtExitNothingIsKeptIfOnlyAFolderWasCollapsed()
    {
        SaveOther("theirs");
        ContainerInfo folder = _mine.ConnectionTreeModel.GetRecursiveChildList().OfType<ContainerInfo>().Single();
        folder.IsExpanded = !folder.IsExpanded;

        _mine.SaveConnections(ConnectionsSaveReason.Exit);
        _mine.KeepOwnVersionAtExit();

        Assert.That(Copies(), Is.Empty);
        Assert.That(NamesIn(Read(_file)), Does.Contain("theirs"));
    }

    [Test]
    public void MyOwnSavesAreNoConflict()
    {
        for (int i = 0; i < 3; i++)
        {
            Rename(_mine, "mine " + i);
            Assert.That(_mine.SaveConnections(), Is.True);
        }

        Thread[] threads = Enumerable.Range(0, 4).Select(_ => new Thread(() => _mine.SaveConnections(ConnectionsSaveReason.Edit))).ToArray();
        foreach (Thread thread in threads) thread.Start();
        foreach (Thread thread in threads) thread.Join();

        Assert.That(_mine.HasFileConflict, Is.False);
        Assert.That(_questions, Is.Zero);
        Assert.That(Directory.GetFiles(_folder), Is.EqualTo(new[] { _file }));
    }

    // A synchronized folder can do both.
    [Test]
    public void AnotherTimeOrAMissingFileIsNoConflict()
    {
        File.SetLastWriteTimeUtc(_file, DateTime.UtcNow.AddHours(1));
        Rename(_mine, "first");
        Assert.That(_mine.SaveConnections(), Is.True);

        File.Delete(_file);
        Assert.That(_mine.SaveConnections(), Is.True);
        Assert.That(NamesIn(Read(_file)), Does.Contain("first"));
    }

    // It is encrypted anew and differs in nearly every byte.
    [TestCase(null, false)]
    [TestCase(Password, false)]
    [TestCase(Password, true)]
    public void TheSameConnectionsSavedByAnotherProgramAreNoConflict(string password, bool isWholeFileEncrypted)
    {
        OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = isWholeFileEncrypted;
        ConnectionTreeModel connections = SyntheticConnections.BuildModel(password);
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(connections);
        ConnectionTreeModel mine = Read(_file, password);
        mine.FileVersion = ConnectionsFileVersion.Read(_file);
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(Read(_file, password));
        Assert.That(ConnectionsFileVersion.Read(_file).HasSameBytes(mine.FileVersion), Is.False);

        mine.GetRecursiveChildList().First().Name = "mine";
        new XmlConnectionsSaver(_file, new SaveFilter()) { IsOpenFile = true }.Save(mine);

        Assert.That(NamesIn(Read(_file, password)), Does.Contain("mine"));
    }

    [Test]
    public void AnotherPasswordOrSecretIsAConflict([Values] bool isMasterPassword)
    {
        ConnectionTreeModel mine = SyntheticConnections.BuildModel(Password);
        new XmlConnectionsSaver(_file, new SaveFilter()) { IsOpenFile = true }.Save(mine);
        ConnectionTreeModel other = Read(_file, Password);
        if (isMasterPassword) other.RootNodes.OfType<RootNodeInfo>().Single().PasswordString = "Synthetic-Other-Password";
        else other.GetRecursiveChildList().First().Password = "Synthetic-Other-Secret";
        new XmlConnectionsSaver(_file, new SaveFilter()).Save(other);

        Assert.That(() => new XmlConnectionsSaver(_file, new SaveFilter()) { IsOpenFile = true }.Save(mine), Throws.TypeOf<ConnectionsFileChangedException>());
    }

    // A file of a newer version, or one that is only half synchronized.
    [TestCase("<?xml version=\"1.0\" encoding=\"utf-8\"?><Connections ConfVersion=\"9.0\" />")]
    [TestCase("<?xml version=\"1.0\" encoding=\"utf-8\"?><Connections ConfVersion=\"3.0\"><No")]
    public void AFileThatCannotBeReadIsNotOverwritten(string content)
    {
        File.WriteAllText(_file, content);
        Rename(_mine, "mine");

        Assert.That(_mine.SaveConnections(), Is.False);

        Assert.That(File.ReadAllText(_file), Is.EqualTo(content));
        Assert.That(_questions, Is.EqualTo(1));
    }

    [Test]
    public void IfTheOtherVersionCannotBeOpenedMineStaysUsable()
    {
        Rename(_mine, "mine");
        File.WriteAllText(_file, "<?xml version=\"1.0\" encoding=\"utf-8\"?><Connections ConfVersion=\"3.0\"><No");
        _mine.SaveConnections();

        Assert.That(() => _mine.ResolveFileConflict(ConnectionsFileConflictAnswer.Reload), Throws.Exception);

        Assert.That(NamesIn(_mine.ConnectionTreeModel), Does.Contain("mine"));
        Assert.That(_mine.HasFileConflict, Is.True);
        _mine.ResolveFileConflict(ConnectionsFileConflictAnswer.Overwrite);
        Assert.That(NamesIn(Read(_file)), Does.Contain("mine"));
    }

    [Test]
    public void SavingToAnotherFileEndsTheConflict()
    {
        MakeConflict();
        string another = Path.Combine(_folder, "another.xml");

        Assert.That(_mine.SaveConnectionsAs(another), Is.True);

        Assert.That(_mine.HasFileConflict, Is.False);
        Assert.That(NamesIn(Read(_file)), Does.Contain("theirs"));
        Assert.That(NamesIn(Read(another)), Does.Contain("mine"));
    }

    [Test]
    public void TheReplacedFileIsLeftWhereItIsAskedFor()
    {
        string path = Path.Combine(_folder, "file.txt");
        string replaced = path + ".old";
        AtomicFile.WriteAllText(path, "first", replaced);
        Assert.That(File.Exists(replaced), Is.False);

        AtomicFile.WriteAllText(path, "second", replaced);

        Assert.That(File.ReadAllText(path), Is.EqualTo("second"));
        Assert.That(File.ReadAllText(replaced), Is.EqualTo("first"));
    }

    private void MakeConflict()
    {
        SaveOther("theirs");
        Rename(_mine, "mine");
        Assert.That(_mine.SaveConnections(), Is.False);
    }

    private void AssertSavesAgain()
    {
        Assert.That(_mine.HasFileConflict, Is.False);
        Rename(_mine, "later");
        Assert.That(_mine.SaveConnections(), Is.True);
        Assert.That(NamesIn(Read(_file)), Does.Contain("later"));
    }

    private void SaveOther(string name)
    {
        Rename(_other, name);
        Assert.That(_other.SaveConnections(), Is.True);
    }

    private ConnectionsService Open()
    {
        ConnectionsService service = new(PuttySessionsManager.Instance);
        service.LoadConnections(false, true, _file);
        return service;
    }

    private static void Rename(ConnectionsService service, string name) =>
        service.ConnectionTreeModel.RootNodes.OfType<RootNodeInfo>().First(root => root.Type == RootNodeType.Connection).Children[0].Name = name;

    private IReadOnlyList<string> Copies() => Directory.GetFiles(_folder, "confCons.conflict-*.xml");

    private string Copy() => Copies().Single();

    private static IEnumerable<string> NamesIn(ConnectionTreeModel connections) => connections.GetRecursiveChildList().Select(node => node.Name);

    private static ConnectionTreeModel Read(string path, string password = null) =>
        new XmlConnectionsDeserializer(() => password?.ConvertToSecureString()).Deserialize(File.ReadAllText(path), true);
}
