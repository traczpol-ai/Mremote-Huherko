using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins.SshTransfer.Browser;
using HuherkoRemote.Plugins.SshTransfer.Login;
using HuherkoRemote.Plugins.SshTransfer.Tests.Support;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Browser;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class SftpBrowserControlTests
{
    private TemporaryDirectory _temp;
    private RecordingMessages _messages;
    private FakeRemoteFiles _remote;
    private FakeBrowserPrompts _prompts;
    private List<BrowserLogin> _logins;
    private SynchronizationContext _previousContext;
    private bool _previousAutoInstall;
    private SftpBrowserControl _control;

    [SetUp]
    public void SetUp()
    {
        _previousContext = SynchronizationContext.Current;

        // Otherwise Application.DoEvents removes the context again when it ends.
        _previousAutoInstall = WindowsFormsSynchronizationContext.AutoInstall;
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        _temp = new TemporaryDirectory();
        _messages = new RecordingMessages();
        _remote = new FakeRemoteFiles().Folder("/data").File("/data/inner").File("/b.txt", "content").File("/a.txt");
        _prompts = new FakeBrowserPrompts { LocalFolder = _temp.Path };
        _logins = [];
        _control = new SftpBrowserControl(
            new FakePluginContext(_messages),
            (login, _) =>
            {
                _logins.Add(login);
                return _remote;
            },
            _prompts);
        _control.CreateControl();
        Assert.That(_control.IsHandleCreated && _control.List.IsHandleCreated, Is.True);
    }

    [TearDown]
    public void TearDown()
    {
        _control.Dispose();
        SynchronizationContext.SetSynchronizationContext(_previousContext);
        WindowsFormsSynchronizationContext.AutoInstall = _previousAutoInstall;
        _temp.Dispose();
    }

    private void Wait(Func<bool> condition = null)
    {
        bool reached = SpinWait.SpinUntil(
            () =>
            {
                Application.DoEvents();
                return condition?.Invoke() ?? !_control.IsBusy;
            },
            TimeSpan.FromSeconds(20));
        Assert.That(reached, Is.True, "The control is still busy: " + _control.StatusText);
    }

    private void Open(string host = "server.example.com")
    {
        _control.Open(new FakeConnection { Hostname = host, Port = 2222, Username = Synthetic.User, Password = Synthetic.Password });
        Wait();
    }

    private void Select(params string[] paths)
    {
        foreach (ListViewItem item in _control.List.Items)
        {
            item.Selected = paths.Contains(((RemoteEntry)item.Tag).FullPath);
        }
    }

    private string[] Shown() => _control.List.Items.Cast<ListViewItem>().Select(item => item.Text).ToArray();

    [Test]
    public void AConnectionIsOpenedAndItsFilesAreShown()
    {
        Open();

        BrowserLogin login = _logins.Single();
        Assert.That(login.Endpoint.ToString(), Is.EqualTo("server.example.com:2222"));
        Assert.That((login.Login.User, login.Login.Password, login.Login.Key), Is.EqualTo((Synthetic.User, Synthetic.Password, (LoginKey)null)));
        Assert.That(login.ToString(), Does.Not.Contain(Synthetic.Password));
        Assert.That(Shown(), Is.EqualTo(new[] { "data/", "a.txt", "b.txt" }));
        Assert.That(_messages.All, Is.Empty);
        Assert.That(_remote.ThreadId, Is.Not.EqualTo(Environment.CurrentManagedThreadId));
    }

    [Test]
    public void WithoutAPasswordNothingIsSent()
    {
        _control.Open(new FakeConnection { Hostname = "server.example.com", Username = Synthetic.User, Password = "" });
        Wait();

        Assert.That(_logins, Is.Empty);
    }

    private static LoginConnection VaultConnection(Task<PluginSshLogin> login) => new() { Hostname = "server.example.com", Port = 2222, Username = "of the connection", Login = login };

    [Test]
    public void TheLoginOfAVaultIsReadAndUsed()
    {
        TaskCompletionSource<PluginSshLogin> vault = new();
        byte[] key = [1, 2, 3];
        LoginConnection connection = VaultConnection(vault.Task);

        _control.Open(connection);
        Assert.That(_control.IsBusy, Is.True);
        Assert.That(_logins, Is.Empty);
        vault.SetResult(new PluginSshLogin { IsFromVault = true, Username = "anna", PrivateKey = key, KeyFile = "settings.ppk" });
        Wait(() => _logins.Count > 0);
        Wait();

        SshLogin login = _logins.Single().Login;
        Assert.That((login.User, login.Password, login.UseAgent), Is.EqualTo(("anna", "", true)));
        Assert.That(login.Key.Content, Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That(key, Is.All.Zero);
        Assert.That(Shown(), Is.Not.Empty);

        _control.Open(connection);
        Assert.That(_control.IsBusy, Is.False, "it is open already");
    }

    [Test]
    public void TheLoginOfAVaultIsNotSentToAnotherServer()
    {
        _control.Open(VaultConnection(Task.FromResult(new PluginSshLogin { IsFromVault = true, Password = "made-up", PrivateKey = [1] })));
        TextBox host = Descendants(_control).OfType<TextBox>().Single(box => box.AccessibleName == "Host");
        Assert.That(_control.Login.HasKey, Is.True);

        host.Text = "other.example.com";

        Assert.That(_control.Login.HasKey, Is.False);
        Assert.That(_control.Login.GetLogin().Password, Is.Empty);
        Assert.That(_logins, Is.Empty, "without a user name nothing is connected");
    }

    [Test]
    public void ARefusedOrFailedVaultConnectsNothing([Values] bool failed)
    {
        _control.Open(VaultConnection(failed ? Task.FromException<PluginSshLogin>(new InvalidOperationException("made-up failure")) : Task.FromResult<PluginSshLogin>(null)));
        Wait();

        Assert.That(_logins, Is.Empty);
        Assert.That(_messages.Errors.Select(message => message.Text), failed ? Has.One.Contains("made-up failure") : Is.Empty);
    }

    [Test]
    public void TheKeyFileOfTheSettingsIsUsed()
    {
        _control.Open(VaultConnection(Task.FromResult(new PluginSshLogin { KeyFile = @"C:\keys\made up.ppk", UseAgent = false })));
        Wait();

        SshLogin login = _logins.Single().Login;
        Assert.That((login.User, login.Key.Path, login.Key.Name, login.UseAgent), Is.EqualTo(("of the connection", @"C:\keys\made up.ppk", "made up.ppk", false)));
    }

    private static IEnumerable<Control> Descendants(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    [Test]
    public void AnotherConnectionClosesTheFirst()
    {
        Open();
        FakeRemoteFiles first = _remote;
        _remote = new FakeRemoteFiles().File("/other.txt");

        Open("other.example.com");

        Assert.That(Shown(), Is.EqualTo(new[] { "other.txt" }));
        Assert.That(first.Disposed.Wait(TimeSpan.FromSeconds(20)), Is.True);
    }

    [Test]
    public void TheSameConnectionIsNotOpenedAgain()
    {
        Open();
        _control.Navigate("/data");
        Wait();

        Open();

        Assert.That(_logins, Has.Count.EqualTo(1));
        Assert.That(_control.Listing.Path, Is.EqualTo("/data"));
    }

    [Test]
    public void ADeletionNeedsAConfirmation()
    {
        Open();
        Select("/a.txt", "/data");
        _prompts.DeleteAnswer = false;
        _control.DeleteSelected();
        Wait();
        Assert.That(_prompts.DeleteQuestions, Is.EqualTo(1));
        Assert.That(_remote.Calls, Is.Empty);

        _prompts.DeleteAnswer = true;
        _control.DeleteSelected();
        Wait();

        Assert.That(Shown(), Is.EqualTo(new[] { "b.txt" }));
        Assert.That(_control.StatusText, Does.StartWith("Done: 3"));
    }

    [Test]
    public void AFolderIsCreatedAndAnEntryRenamed()
    {
        Open();
        _prompts.Name = "new";
        _control.CreateFolder();
        Wait();
        Assert.That(Shown(), Has.Member("new/"));

        Select("/a.txt");
        _prompts.Name = "z.txt";
        _control.RenameSelected();
        Wait();

        Assert.That(Shown(), Is.EqualTo(new[] { "data/", "new/", "b.txt", "z.txt" }));
    }

    [Test]
    public void FilesAreDownloadedAndUploaded()
    {
        Open();
        Select("/b.txt");
        _control.DownloadSelected();
        Wait();
        string local = _temp.File("b.txt");
        Assert.That(File.ReadAllText(local), Is.EqualTo("content"));

        _control.Navigate("/data");
        Wait();
        _prompts.LocalFiles = [local];
        _control.UploadFiles();
        Wait();

        Assert.That(_remote.Content("/data/b.txt"), Is.EqualTo("content"));
        Assert.That(Shown(), Is.EqualTo(new[] { "b.txt", "inner" }));
    }

    [Test]
    public void WhatWasLeftOutIsReported()
    {
        _remote.Pipe("/pipe");
        Open();
        Select("/pipe", "/a.txt");

        _control.DownloadSelected();
        Wait();

        Assert.That(_control.StatusText, Is.EqualTo("Done: 1, kept: 0, failed: 1"));
        Assert.That(_messages.All.Single().Text, Does.Contain("/pipe: "));
    }

    [Test]
    public void ClosingTheTabStopsADownload()
    {
        Open();
        ManualResetEventSlim started = new(false);
        _remote.DuringDownload = (_, token) =>
        {
            started.Set();
            token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
        };
        Select("/b.txt");
        _control.DownloadSelected();
        Assert.That(started.Wait(TimeSpan.FromSeconds(20)), Is.True);

        _control.Dispose();

        Assert.That(_remote.Disposed.Wait(TimeSpan.FromSeconds(20)), Is.True);
        Application.DoEvents();
        Assert.That(Directory.GetFiles(_temp.Path), Is.Empty);
        Assert.That(_messages.All, Is.Empty);
    }

    [Test]
    public void ARunningDownloadIsNotEndedByAnotherConnectionButByCancel()
    {
        Open();
        _remote.DuringDownload = (_, token) => token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
        Select("/b.txt");
        _control.DownloadSelected();

        _control.Open(new FakeConnection { Hostname = "other.example.com", Username = "u", Password = "p" });

        Assert.That(_control.IsBusy, Is.True);
        Assert.That(_messages.All.Single().Kind, Is.EqualTo("warning"));
        _control.CancelOperation();
        Wait();
        Assert.That(_control.StatusText, Is.EqualTo("Cancelled."));
        Assert.That(_logins, Has.Count.EqualTo(1));
        Assert.That(Shown(), Has.Length.EqualTo(3));
        Assert.That(Directory.GetFiles(_temp.Path), Is.Empty);
    }

    [Test]
    public void ALostConnectionIsShownAndCanBeMadeAgain()
    {
        Open();
        _remote.Abort();
        _control.Navigate("/data");
        Wait();

        Assert.That(_messages.Errors, Has.Count.EqualTo(1));
        Assert.That(Shown(), Is.Empty);
        _remote = new FakeRemoteFiles().File("/again");

        _control.Connect();
        Wait();

        Assert.That(Shown(), Is.EqualTo(new[] { "again" }));
    }

    [Test]
    public void AFolderThatCannotBeReadKeepsTheList()
    {
        Open();
        _control.Navigate("/a.txt");
        Wait();

        Assert.That(_messages.Errors, Has.Count.EqualTo(1));
        Assert.That(Shown(), Has.Length.EqualTo(3));
        Assert.That(_control.Listing.Path, Is.EqualTo("/"));
    }

    [Test]
    public void TheQuestionAboutAnExistingFileKeepsItByDefault()
    {
        using OverwriteDialog dialog = new(new OverwriteQuestion("/a\u202Eb", 1, null, 2, FakeRemoteFiles.Modified), new BrowserTexts((_, fallback) => fallback));

        Assert.That(((Button)dialog.AcceptButton).Text, Is.EqualTo("Keep"));
        Assert.That(((Button)dialog.CancelButton).Text, Is.EqualTo("Cancel"));
        Assert.That(dialog.Answer, Is.EqualTo(OverwriteAnswer.Cancel));
    }

    [Test]
    public void ThePluginMakesOneWindowAtATime()
    {
        SftpBrowserPlugin plugin = new();
        plugin.Initialize(new FakePluginContext(_messages));
        using Control first = plugin.CreateControl();

        Assert.That(plugin.CreateControl(), Is.SameAs(first));
        Assert.That(plugin.ToolWindow.WindowTitle, Is.EqualTo("SFTP Files"));
        Assert.DoesNotThrow(() => plugin.OnBeforeShow(null));
        first.Dispose();
        using Control second = plugin.CreateControl();
        Assert.That(second, Is.Not.SameAs(first));
    }

    private sealed class LoginConnection : FakeConnection, ISshLoginProvider
    {
        public Task<PluginSshLogin> Login { get; init; }

        public Task<PluginSshLogin> ReadSshLoginAsync() => Login;
    }

    private class FakeConnection : IPluginConnection
    {
        public string Hostname { get; set; } = string.Empty;

        public bool IsContainer => false;

        public string Name { get; set; } = string.Empty;

        public string ProtocolId => PluginProtocolIds.Ssh2;

        public int Port { get; set; } = 22;

        public string Username { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        public string Domain { get; set; } = string.Empty;

        public string GetPluginProperty(string key, string defaultValue = "") => defaultValue;

        public IReadOnlyDictionary<string, string> GetPluginProperties() => new Dictionary<string, string>();

        public void SetPluginProperty(string key, string value)
        {
        }

        public bool TryGetPluginProperty(string key, out string value)
        {
            value = string.Empty;
            return false;
        }
    }
}
