using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>The server and the login that the user entered.</summary>
internal sealed record BrowserLogin(HostEndpoint Endpoint, SshLogin Login)
{
    // The text that a record makes of itself would contain the password.
    public override string ToString() => Endpoint.ToString();
}

/// <summary>
/// Shows the files of a server and works on them. One operation runs at a time, on a thread of its own; the UI
/// thread never waits for it. Closing the control stops it.
/// </summary>
internal sealed class SftpBrowserControl : UserControl
{
    private const int MaxReported = 20;

    private readonly IPluginContext _context;
    private readonly BrowserTexts _texts;
    private readonly LoginTexts _loginTexts;
    private readonly LoginFields _login;
    private readonly IBrowserPrompts _prompts;
    private readonly Func<BrowserLogin, CancellationToken, IRemoteFiles> _connect;
    private readonly System.Windows.Forms.Timer _progressTimer = new() { Interval = 200 };

    private readonly TextBox _host = new() { Width = 200 };
    private readonly TextBox _port = new() { Text = "22", Width = 50 };
    private readonly TextBox _user = new() { Width = 140 };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Width = 140 };
    private readonly TextBox _path = new() { Dock = DockStyle.Fill };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, FullRowSelect = true, HideSelection = false, View = View.Details };
    private readonly Label _status = new() { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, UseMnemonic = false };
    private readonly ProgressBar _progressBar = new() { Dock = DockStyle.Fill, Maximum = TransferProgress.Complete };
    private readonly Button _connectButton;
    private readonly Button _upButton;
    private readonly Button _refreshButton;
    private readonly Button _downloadButton;
    private readonly Button _uploadFilesButton;
    private readonly Button _uploadFolderButton;
    private readonly Button _newFolderButton;
    private readonly Button _renameButton;
    private readonly Button _deleteButton;
    private readonly Button _cancelButton;

    private IRemoteFiles? _files;
    private RemoteListing? _listing;
    private Operation? _running;
    private string _server = string.Empty;
    private int _sortColumn;
    private bool _sortDescending;
    private bool _connectWhenShown;
    private bool _isReadingLogin;
    private (string Name, string Host, string Port, string User) _opened;

    private sealed class Operation
    {
        // Not disposed: Cancel may be called at any time, and the source holds no timer.
        public CancellationTokenSource Cancellation { get; } = new();

        public OperationProgress Progress { get; } = new();

        /// <summary>Ends, without an error, when the thread of the operation ends.</summary>
        public Task Ended { get; set; } = Task.CompletedTask;
    }

    private sealed record Outcome(IRemoteFiles? Files = null, RemoteListing? Listing = null, OperationReport? Report = null);

    public SftpBrowserControl(IPluginContext context)
        : this(context, null, null)
    {
    }

    /// <summary>For tests, which bring their own server and user.</summary>
    internal SftpBrowserControl(IPluginContext context, Func<BrowserLogin, CancellationToken, IRemoteFiles>? connect, IBrowserPrompts? prompts)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _texts = new BrowserTexts(context.Resources.GetString);
        _loginTexts = new LoginTexts(context.Resources.GetString);
        _login = new LoginFields(_host, _port, _user, _password, _loginTexts);
        _prompts = prompts ?? new BrowserPrompts(this, _texts);
        _connect = connect ?? ConnectToServer;
        _connectButton = CreateButton(_texts.Connect, ToggleConnection);
        _upButton = CreateButton(_texts.Up, GoUp);
        _refreshButton = CreateButton(_texts.Refresh, RefreshList);
        _downloadButton = CreateButton(_texts.Download, DownloadSelected);
        _uploadFilesButton = CreateButton(_texts.UploadFiles, UploadFiles);
        _uploadFolderButton = CreateButton(_texts.UploadFolder, UploadFolder);
        _newFolderButton = CreateButton(_texts.NewFolder, CreateFolder);
        _renameButton = CreateButton(_texts.Rename, RenameSelected);
        _deleteButton = CreateButton(_texts.Delete, DeleteSelected);
        _cancelButton = CreateButton(_texts.Cancel, CancelOperation);
        InitializeLayout();
        _progressTimer.Tick += (_, _) => ShowProgress();
        _status.Text = _texts.NotConnected;
        UpdateButtons();
    }

    internal bool IsBusy => _running is not null || _isReadingLogin;

    internal RemoteListing? Listing => _listing;

    internal string StatusText => _status.Text;

    internal ListView List => _list;

    internal LoginFields Login => _login;

    private bool IsReady => _files is not null && _listing is not null && !IsBusy;

    private List<RemoteEntry> Selected => _list.SelectedItems.Cast<ListViewItem>().Select(item => (RemoteEntry)item.Tag!).ToList();

    /// <summary>Takes the server and the login from a connection, and connects if nothing is missing.</summary>
    public void Open(IPluginConnection? connection)
    {
        if (connection is null || connection.IsContainer)
        {
            return;
        }

        if (IsBusy)
        {
            _context.Messages.Warning(string.Format(_texts.Busy, _server));
            return;
        }

        string port = (connection.Port > 0 ? connection.Port : HostEndpoint.DefaultPort).ToString(CultureInfo.InvariantCulture);
        string user = SshConnectionSetup.UserName(connection);
        (string, string, string, string) opened = (connection.Name, connection.Hostname, port, user);

        // The user name of a login from a password vault is not the one of the connection.
        if (_files is not null && _host.Text == connection.Hostname && _port.Text == port && (_user.Text == user || _opened == opened))
        {
            return;
        }

        CloseConnection();
        _opened = opened;
        _server = connection.Hostname;
        _host.Text = connection.Hostname;
        _port.Text = port;
        _login.Fill(new PluginSshLogin(), user);
        _ = FillLoginAsync(connection, user);
    }

    /// <summary>It does not throw: nobody waits for it.</summary>
    private async Task FillLoginAsync(IPluginConnection connection, string user)
    {
        PluginSshLogin? login = null;
        _isReadingLogin = true;
        _status.Text = _loginTexts.ReadingLogin;
        UpdateButtons();
        try
        {
            login = await SshConnectionSetup.ReadLoginAsync(connection);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                ReportFailure(ex.Message);
            }
        }

        _isReadingLogin = false;
        if (IsDisposed || Disposing)
        {
            Array.Clear(login?.PrivateKey ?? []);
            return;
        }

        if (_status.Text == _loginTexts.ReadingLogin)
        {
            _status.Text = _texts.NotConnected;
        }

        UpdateButtons();
        if (login is null)
        {
            return;
        }

        _login.Fill(login, login.IsFromVault ? login.Username : user);
        if (_host.Text.Length == 0 || _user.Text.Length == 0 || (_password.Text.Length == 0 && !_login.HasKey))
        {
            return;
        }

        // A question about the host key needs the window, which is shown only after this.
        if (IsHandleCreated)
        {
            Connect();
        }
        else
        {
            _connectWhenShown = true;
        }
    }

    internal void Navigate(string path) => Start(_texts.Listing, (files, operation) => new Outcome(Listing: files.List(path, operation.Cancellation.Token)));

    internal void CancelOperation()
    {
        if (_running is not { } operation)
        {
            return;
        }

        _status.Text = _texts.Cancelling;
        operation.Cancellation.Cancel();

        // Most operations stop by themselves. One which waits for a silent server needs to lose its connection.
        if (_files is { } files)
        {
            _ = Task.Run(() => AbortIfStillRunning(files, operation));
        }
    }

    internal void DownloadSelected()
    {
        List<RemoteEntry> entries = Selected;
        if (!IsReady || entries.Count == 0 || _prompts.PickLocalFolder(_texts.DownloadTo) is not { } folder)
        {
            return;
        }

        Start(_texts.Working, (files, operation) => new Outcome(
            Report: new DownloadJob(files, _texts, new OverwriteChoice(_prompts.AskOverwrite), operation.Progress, operation.Cancellation.Token).Run(entries, folder)));
    }

    internal void DeleteSelected()
    {
        List<RemoteEntry> entries = Selected;
        if (!IsReady || entries.Count == 0 || !_prompts.ConfirmDelete(entries))
        {
            return;
        }

        StartChange((job, folder) => job.Delete(folder, entries));
    }

    internal void RenameSelected()
    {
        if (!IsReady || Selected is not [RemoteEntry entry] || _prompts.AskName(_texts.NewName, entry.Name) is not { } name || name == entry.Name)
        {
            return;
        }

        StartChange((job, folder) => job.Rename(folder, entry, name));
    }

    internal void CreateFolder()
    {
        if (IsReady && _prompts.AskName(_texts.NewFolderName, string.Empty) is { } name)
        {
            StartChange((job, folder) => job.CreateFolder(folder, name));
        }
    }

    internal void UploadFiles()
    {
        if (IsReady && _prompts.PickLocalFiles() is { Count: > 0 } paths)
        {
            Upload(paths);
        }
    }

    internal void UploadFolder()
    {
        if (IsReady && _prompts.PickLocalFolder(_texts.UploadFrom) is { } path)
        {
            Upload([path]);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_connectWhenShown)
        {
            _connectWhenShown = false;
            BeginInvoke(Connect);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _running?.Cancellation.Cancel();
            CloseConnection();
            _login.Dispose();
            _progressTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Button CreateButton(string text, Action action)
    {
        Button button = new() { AutoSize = true, FlatStyle = FlatStyle.Flat, Text = text };
        button.Click += (_, _) => action();
        return button;
    }

    private static FlowLayoutPanel CreateRow() => new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };

    private static TableLayoutPanel CreateBar(int columns)
    {
        TableLayoutPanel bar = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = columns, Dock = DockStyle.Fill, RowCount = 1 };
        bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return bar;
    }

    private static void AddField(FlowLayoutPanel row, string caption, TextBox box)
    {
        box.AccessibleName = caption;
        row.Controls.Add(new Label { Anchor = AnchorStyles.Left, AutoSize = true, Text = caption + ":" });
        row.Controls.Add(box);
    }

    private void InitializeLayout()
    {
        SuspendLayout();
        Dock = DockStyle.Fill;
        Padding = new Padding(6);

        FlowLayoutPanel login = CreateRow();
        AddField(login, _texts.Host, _host);
        AddField(login, _texts.Port, _port);
        AddField(login, _texts.User, _user);
        AddField(login, _texts.Password, _password);
        _login.KeyFile.Width = 160;
        AddField(login, _loginTexts.PrivateKey, _login.KeyFile);
        _login.Browse.AutoSize = true;
        _login.Browse.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        login.Controls.Add(_login.Browse);
        login.Controls.Add(_connectButton);

        TableLayoutPanel location = CreateBar(3);
        location.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        location.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        location.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        location.Controls.Add(_upButton);
        location.Controls.Add(_path);
        location.Controls.Add(_refreshButton);

        FlowLayoutPanel commands = CreateRow();
        commands.Controls.AddRange([_downloadButton, _uploadFilesButton, _uploadFolderButton, _newFolderButton, _renameButton, _deleteButton]);

        TableLayoutPanel bottom = CreateBar(3);
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(_status);
        bottom.Controls.Add(_progressBar);
        bottom.Controls.Add(_cancelButton);

        _list.Columns.Add(_texts.FileName, LogicalToDeviceUnits(320));
        _list.Columns.Add(_texts.Size, LogicalToDeviceUnits(90), HorizontalAlignment.Right);
        _list.Columns.Add(_texts.Modified, LogicalToDeviceUnits(140));
        _list.Columns.Add(_texts.Permissions, LogicalToDeviceUnits(100));
        _list.ColumnClick += (_, e) => SortBy(e.Column);
        _list.ItemActivate += (_, _) => OpenSelected();
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.KeyDown += OnListKeyDown;
        _path.KeyDown += (_, e) => OnEnter(e, GoToEnteredPath);
        _password.KeyDown += (_, e) => OnEnter(e, Connect);
        _login.KeyFile.KeyDown += (_, e) => OnEnter(e, Connect);

        TableLayoutPanel root = new() { ColumnCount = 1, Dock = DockStyle.Fill, RowCount = 5 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(login);
        root.Controls.Add(location);
        root.Controls.Add(commands);
        root.Controls.Add(_list);
        root.Controls.Add(bottom);
        Controls.Add(root);
        ResumeLayout(true);
    }

    private static void OnEnter(KeyEventArgs e, Action action)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            action();
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        Action? action = e.KeyData switch
        {
            Keys.F2 => RenameSelected,
            Keys.F5 => RefreshList,
            Keys.Delete => DeleteSelected,
            Keys.Back => GoUp,
            _ => null,
        };
        if (action is not null)
        {
            e.Handled = true;
            action();
        }
    }

    private void UpdateButtons()
    {
        int selected = IsReady ? _list.SelectedItems.Count : 0;
        bool canLogIn = _files is null && !IsBusy;
        _host.Enabled = _port.Enabled = _user.Enabled = _password.Enabled = _login.KeyFile.Enabled = _login.Browse.Enabled = canLogIn;
        _connectButton.Enabled = !IsBusy;
        _connectButton.Text = _files is null ? _texts.Connect : _texts.Disconnect;
        _path.Enabled = _upButton.Enabled = _refreshButton.Enabled = IsReady;
        _uploadFilesButton.Enabled = _uploadFolderButton.Enabled = _newFolderButton.Enabled = IsReady;
        _downloadButton.Enabled = _deleteButton.Enabled = selected > 0;
        _renameButton.Enabled = selected == 1;
        _cancelButton.Enabled = _running is not null;
    }

    private void ToggleConnection()
    {
        if (_files is null)
        {
            Connect();
        }
        else if (!IsBusy)
        {
            CloseConnection();
        }
    }

    internal void Connect()
    {
        if (IsBusy || IsDisposed || _files is not null)
        {
            return;
        }

        if (!int.TryParse(_port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || _host.Text.Length == 0 || _user.Text.Length == 0)
        {
            ReportFailure(_texts.PleaseFill);
            return;
        }

        if (!HostEndpoint.TryCreate(_host.Text, port, out HostEndpoint? endpoint, out string error))
        {
            ReportFailure(error);
            return;
        }

        BrowserLogin login = new(endpoint, _login.GetLogin());
        _server = endpoint.ToString();
        _ = RunAsync(_texts.Connecting, operation =>
        {
            IRemoteFiles files = _connect(login, operation.Cancellation.Token);
            try
            {
                return new Outcome(files, files.List(".", operation.Cancellation.Token));
            }
            catch
            {
                files.Dispose();
                throw;
            }
        });
    }

    private SshNetRemoteFiles ConnectToServer(BrowserLogin login, CancellationToken cancellationToken)
    {
        HostKeyConnector connector = SshConnectionSetup.CreateHostKeyConnector(_context, this);
        using PreparedLogin prepared = SshConnectionSetup.CreateLoginPreparer(_context, this).Prepare(login.Login, cancellationToken);
        return new SshNetRemoteFiles(
            connector.Connect(login.Endpoint, () => SecureTransferService.CreateSftpClient(prepared.CreateConnectionInfo(login.Endpoint)), cancellationToken),
            message => _context.Messages.Warning(message, logOnly: true));
    }

    private void OpenSelected()
    {
        if (!IsReady || Selected is not [RemoteEntry entry])
        {
            return;
        }

        // A file is never opened: it comes from the server and could be a program.
        if (entry.Kind is RemoteKind.Directory or RemoteKind.Link)
        {
            Navigate(entry.FullPath);
        }
    }

    private void GoUp()
    {
        if (IsReady)
        {
            Navigate(RemotePath.Parent(_listing!.Path));
        }
    }

    private void RefreshList()
    {
        if (IsReady)
        {
            Navigate(_listing!.Path);
        }
    }

    private void GoToEnteredPath()
    {
        string path = _path.Text.Trim();
        if (IsReady && path.Length > 0)
        {
            Navigate(path.StartsWith('/') ? path : _listing!.Path.TrimEnd('/') + "/" + path);
        }
    }

    private void Upload(IReadOnlyList<string> paths)
    {
        string folder = _listing!.Path;
        Start(_texts.Working, (files, operation) => new Outcome(
            Report: new UploadJob(files, _texts, new OverwriteChoice(_prompts.AskOverwrite), operation.Progress, operation.Cancellation.Token).Run(paths, folder)),
            refresh: true);
    }

    private void StartChange(Func<ChangeJob, string, OperationReport> change)
    {
        string folder = _listing!.Path;
        Start(_texts.Working, (files, operation) => new Outcome(
            Report: change(new ChangeJob(files, _texts, operation.Progress, operation.Cancellation.Token), folder)),
            refresh: true);
    }

    private void Start(string status, Func<IRemoteFiles, Operation, Outcome> work, bool refresh = false)
    {
        if (IsReady)
        {
            IRemoteFiles files = _files!;
            _ = RunAsync(status, operation => work(files, operation), refresh);
        }
    }

    /// <summary>Runs the work on a thread of its own and shows how it ended. It does not throw because of the work.</summary>
    private async Task RunAsync(string status, Func<Operation, Outcome> work, bool refresh = false)
    {
        Operation operation = new();
        _running = operation;
        _status.Text = status;
        _progressTimer.Start();
        UpdateButtons();

        IRemoteFiles? files = _files;
        bool connected = false;
        Task<Outcome> task = Task.Factory.StartNew(
            () =>
            {
                try
                {
                    return work(operation);
                }
                finally
                {
                    connected = files?.IsConnected == true;
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        operation.Ended = Task.WhenAny(task);

        Outcome? outcome = null;
        Exception? failure = null;
        try
        {
            outcome = await task;
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        _running = null;
        if (IsDisposed || Disposing)
        {
            // The connection was made while the window was being closed.
            CloseInBackground(outcome?.Files, operation.Ended);
            return;
        }

        _progressTimer.Stop();
        _progressBar.Value = 0;
        if (outcome?.Files is not null)
        {
            _files = outcome.Files;
            connected = true;
        }

        string result = Show(outcome, failure, operation.Cancellation.IsCancellationRequested);
        if (_files is not null && !connected)
        {
            CloseConnection();
        }

        UpdateButtons();
        if (refresh && IsReady)
        {
            // What was done stays visible, also if only a part of it was.
            string folder = _listing!.Path;
            await RunAsync(result, next => new Outcome(Listing: files!.List(folder, next.Cancellation.Token)));
            if (!IsDisposed && _files is not null)
            {
                _status.Text = result;
            }
        }
    }

    /// <summary>Shows how an operation ended, and returns the text for the status line.</summary>
    private string Show(Outcome? outcome, Exception? failure, bool cancelled)
    {
        if (failure is not null)
        {
            // The connection of a cancelled operation may have been closed, which gives another error.
            if (failure is OperationCanceledException || cancelled)
            {
                _status.Text = _texts.Cancelled;
            }
            else
            {
                ReportFailure(failure.Message);
            }
        }
        else if (outcome?.Listing is { } listing)
        {
            ShowListing(listing);
        }
        else if (outcome?.Report is { } report)
        {
            _status.Text = string.Format(_texts.Summary, report.Done, report.Skipped, report.Failed);
            if (report.Failed > 0)
            {
                IEnumerable<string> lines = report.Failures.Take(MaxReported);
                if (report.Failed > MaxReported)
                {
                    lines = lines.Append(string.Format(_texts.More, report.Failed - MaxReported));
                }

                _context.Messages.Warning(_texts.SomeFailed + Environment.NewLine + string.Join(Environment.NewLine, lines));
            }
        }

        return _status.Text;
    }

    private void ReportFailure(string reason)
    {
        _status.Text = reason.ReplaceLineEndings(" ");
        _context.Messages.Error(_texts.OperationFailed + Environment.NewLine + reason);
    }

    private void ShowListing(RemoteListing listing)
    {
        _listing = listing;
        _path.Text = listing.Path;
        FillList();
        _status.Text = string.Format(_texts.Items, listing.Entries.Count);
        if (listing.Unusable > 0)
        {
            _context.Messages.Warning(DisplayText.Clean(listing.Path) + ": " + string.Format(_texts.UnusableNames, listing.Unusable));
        }
    }

    private void FillList()
    {
        ListViewItem[] items = Sorted(_listing?.Entries ?? []).Select(entry => new ListViewItem(
        [
            entry.Kind switch
            {
                RemoteKind.Directory => DisplayText.Clean(entry.Name) + "/",
                RemoteKind.Link => DisplayText.Clean(entry.Name) + " ->",
                _ => DisplayText.Clean(entry.Name),
            },
            entry.Kind == RemoteKind.File ? DisplayText.Size(entry.Size) : string.Empty,
            DisplayText.Time(entry.Modified),
            entry.Permissions,
        ])
        {
            Tag = entry,
        }).ToArray();

        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange(items);
        _list.EndUpdate();
    }

    private IEnumerable<RemoteEntry> Sorted(IReadOnlyList<RemoteEntry> entries)
    {
        IComparer<RemoteEntry> comparer = Comparer<RemoteEntry>.Create((left, right) =>
        {
            int order = _sortColumn switch
            {
                1 => left.Size.CompareTo(right.Size),
                2 => Nullable.Compare(left.Modified, right.Modified),
                3 => string.CompareOrdinal(left.Permissions, right.Permissions),
                _ => 0,
            };
            if (order == 0)
            {
                order = string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
            }

            return _sortDescending ? -order : order;
        });
        return entries.OrderBy(entry => entry.Kind != RemoteKind.Directory).ThenBy(entry => entry, comparer);
    }

    private void SortBy(int column)
    {
        _sortDescending = column == _sortColumn && !_sortDescending;
        _sortColumn = column;
        FillList();
        UpdateButtons();
    }

    private void ShowProgress()
    {
        if (_running is not { } operation)
        {
            return;
        }

        _progressBar.Value = operation.Progress.Percent;
        if (operation.Progress.Text is { Length: > 0 } text && !operation.Cancellation.IsCancellationRequested)
        {
            _status.Text = DisplayText.Clean(text);
        }
    }

    /// <summary>Forgets the connection and closes it without waiting for it.</summary>
    private void CloseConnection()
    {
        _connectWhenShown = false;
        CloseInBackground(_files, _running?.Ended ?? Task.CompletedTask);
        _files = null;
        _listing = null;
        if (IsDisposed || Disposing)
        {
            return;
        }

        FillList();
        _path.Clear();
        UpdateButtons();
    }

    private void CloseInBackground(IRemoteFiles? files, Task ended)
    {
        if (files is null)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                if (await Task.WhenAny(ended, Task.Delay(SftpUploadTimings.Default.CancelGrace)) != ended)
                {
                    files.Abort();
                }

                files.Dispose();
            }
            catch (Exception ex)
            {
                // Nobody is left to tell it to.
                Trace.WriteLine($"SftpBrowser: closing the connection failed: {ex.Message}");
            }
        });
    }

    private static async Task AbortIfStillRunning(IRemoteFiles files, Operation operation)
    {
        if (await Task.WhenAny(operation.Ended, Task.Delay(SftpUploadTimings.Default.CancelGrace)) != operation.Ended)
        {
            files.Abort();
        }
    }
}
