using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Connection;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Themes;
using HuherkoRemote.Tree;
using HuherkoRemote.UI.Controls;
using HuherkoRemote.UI.Controls.ModelList;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.UI.Window
{
    /// <summary>Lists the connections that match a text. It can be docked anywhere, and leaves the tree as it is.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class ConnectionSearchWindow : BaseWindow
    {
        // Every row is a real item of Windows, and nobody reads more.
        internal const int MostResults = 200;

        private readonly ConnectionsService _connectionsService;
        private readonly Action<ConnectionInfo> _open;
        private readonly Action<ConnectionInfo> _showInTree;

        internal readonly HuherkoTextBox SearchText = new() { Dock = DockStyle.Top, Name = "txtSearchText" };
        internal readonly HuherkoLabel Count = new() { Dock = DockStyle.Bottom, AutoSize = false, Height = 18, Name = "lblCount" };
        private readonly HuherkoListView _results = new()
        {
            Dock = DockStyle.Fill, FullRowSelect = true, MultiSelect = false, ShowGroups = false, HideSelection = false, Name = "lvResults"
        };
        private readonly ModelListColumn _name = new() { AspectName = nameof(ConnectionSearch.Result.Name), Width = 160, IsEditable = false };
        private readonly ModelListColumn _folder = new() { AspectName = nameof(ConnectionSearch.Result.Folder), Width = 160, IsEditable = false };
        private readonly ModelListColumn _hostname = new() { AspectName = nameof(ConnectionSearch.Result.Hostname), Width = 140, IsEditable = false };
        private readonly ModelListColumn _protocol = new() { AspectName = nameof(ConnectionSearch.Result.Protocol), Width = 70, IsEditable = false };
        private readonly ContextMenuStrip _menu = new();
        private readonly ToolStripMenuItem _menuOpen = new() { Image = Properties.Resources.Run_16x };
        private readonly ToolStripMenuItem _menuShowInTree = new();
        // Typing and large changes of the list come in many small steps.
        private readonly Timer _delay = new() { Interval = 200 };
        private ConnectionTreeModel _model;

        public ConnectionSearchWindow()
            : this(Runtime.ConnectionsService, connection => Runtime.ConnectionInitiator.OpenConnection(connection),
                   connection => AppWindows.TreeForm.ShowConnection(connection))
        {
        }

        internal ConnectionSearchWindow(ConnectionsService connectionsService, Action<ConnectionInfo> open, Action<ConnectionInfo> showInTree)
        {
            _connectionsService = connectionsService;
            _open = open;
            _showInTree = showInTree;

            WindowType = WindowType.ConnectionSearch;
            DockPnl = new DockContent();
            Name = nameof(ConnectionSearchWindow);
            Icon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.Search_16x);
            HideOnClose = true;
            DockAreas = DockAreas.DockLeft | DockAreas.DockRight | DockAreas.DockTop | DockAreas.DockBottom | DockAreas.Float;
            ClientSize = new Size(540, 300);

            _results.AllColumns.AddRange([_name, _folder, _hostname, _protocol]);
            _results.Columns.AddRange([_name, _folder, _hostname, _protocol]);
            _menu.Items.AddRange([_menuOpen, _menuShowInTree]);
            _results.ContextMenuStrip = _menu;
            // The control that fills the rest is laid out last if it comes first.
            Controls.AddRange([_results, Count, SearchText]);
            SearchText.TabIndex = 0;
            _results.TabIndex = 1;

            SearchText.TextChanged += (_, _) => SearchSoon();
            SearchText.KeyDown += SearchText_KeyDown;
            _results.ItemActivate += (_, _) => WithSelected(_open);
            _results.KeyDown += Results_KeyDown;
            _menu.Opening += (_, e) => e.Cancel = Selected == null;
            _menuOpen.Click += (_, _) => WithSelected(_open);
            _menuShowInTree.Click += (_, _) => WithSelected(_showInTree);
            _delay.Tick += (_, _) => Search();

            _connectionsService.ConnectionsLoaded += OnConnectionsLoaded;
            Follow(_connectionsService.ConnectionTreeModel);
            ThemeManager.getInstance().SubscribeUntilDisposed(this, ApplyTheme);
            ApplyTheme();
            ApplyLanguage();
        }

        internal IReadOnlyList<ConnectionSearch.Result> Results => _results.Objects.Cast<ConnectionSearch.Result>().ToList();

        private ConnectionInfo Selected => (_results.SelectedObject as ConnectionSearch.Result)?.Connection;

        /// <summary>Shows the window where it was last, or below the other windows at the left the first time.</summary>
        internal void ShowIn(DockPanel dockPanel)
        {
            if (DockPanel == null)
                Show(dockPanel, DockState.DockBottom);
            else
                Show(dockPanel);

            // Activate does nothing for a window that only shows its tab at the edge.
            if (DockState is DockState.DockLeftAutoHide or DockState.DockRightAutoHide or DockState.DockTopAutoHide or DockState.DockBottomAutoHide)
                dockPanel.ActiveAutoHideContent = this;
            Activate();
            SearchText.Focus();
            SearchText.SelectAll();
        }

        internal void RefreshUiLanguage()
        {
            if (IsDisposed) return;
            ApplyLanguage();
            Search();
        }

        private void ApplyLanguage()
        {
            SetFormText(Language.ConnectionSearch);
            SearchText.PlaceholderText = Language.ConnectionSearchPrompt;
            _name.Text = Language.Name;
            _folder.Text = Language.ConnectionSearchFolder;
            _hostname.Text = Language.HostnameIp;
            _protocol.Text = Language.Protocol;
            _menuOpen.Text = Language.Connect;
            _menuShowInTree.Text = Language.ConnectionSearchShowInTree;
        }

        private void SearchSoon()
        {
            _delay.Stop();
            _delay.Start();
        }

        internal void Search()
        {
            _delay.Stop();
            List<ConnectionSearch.Result> found = ConnectionSearch.Find(_model, SearchText.Text);
            _results.SetObjects(found.Take(MostResults), preserveState: true);
            if (_results.SelectedIndex < 0 && found.Count > 0)
                _results.SelectedIndex = 0;
            Count.Text = string.IsNullOrWhiteSpace(SearchText.Text) ? ""
                : found.Count > MostResults ? string.Format(Language.ConnectionSearchTooMany, MostResults, found.Count)
                : string.Format(Language.ConnectionSearchCount, found.Count);
        }

        private void WithSelected(Action<ConnectionInfo> action)
        {
            // It can have been deleted since the last search.
            if (Selected is { } connection && _model?.RootNodes.Contains(connection.GetRootParent()) == true)
                action(connection);
        }

        private void SearchText_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Enter:
                    if (_delay.Enabled) Search();
                    WithSelected(_open);
                    break;
                case Keys.Down:
                    if (_delay.Enabled) Search();
                    _results.Focus();
                    break;
                case Keys.Escape:
                    SearchText.Clear();
                    break;
                default:
                    return;
            }

            e.Handled = true;
            // Without the sound for a key that the box does not use
            e.SuppressKeyPress = true;
        }

        private void Results_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Escape) return;
            SearchText.Focus();
            SearchText.SelectAll();
            e.Handled = true;
        }

        private void OnConnectionsLoaded(object sender, ConnectionsLoadedEventArgs e) => OnUiThread(() =>
        {
            Follow(e.NewConnectionTreeModel);
            Search();
        });

        private void Follow(ConnectionTreeModel model)
        {
            if (_model != null)
            {
                _model.CollectionChanged -= OnListChanged;
                _model.PropertyChanged -= OnConnectionChanged;
            }

            _model = model;
            if (model == null) return;
            model.CollectionChanged += OnListChanged;
            model.PropertyChanged += OnConnectionChanged;
        }

        private void OnListChanged(object sender, NotifyCollectionChangedEventArgs e) => OnUiThread(SearchSoon);

        private void OnConnectionChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(ConnectionInfo.Name) or nameof(ConnectionInfo.Hostname) or nameof(ConnectionInfo.Description) or nameof(ConnectionInfo.Protocol))
                OnUiThread(SearchSoon);
        }

        private void OnUiThread(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
                BeginInvoke(action);
            else
                action();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _connectionsService.ConnectionsLoaded -= OnConnectionsLoaded;
                Follow(null);
                _delay.Dispose();
                _menu.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
