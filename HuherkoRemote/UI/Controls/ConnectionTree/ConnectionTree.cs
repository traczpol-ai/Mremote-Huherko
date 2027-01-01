using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.Putty;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Status;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.Themes;
using HuherkoRemote.Tools.Clipboard;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.ClickHandlers;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Controls.ModelList;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;

// ReSharper disable ArrangeAccessorOwnerBody

namespace HuherkoRemote.UI.Controls.ConnectionTree
{
    [SupportedOSPlatform("windows")]
    public partial class ConnectionTree : ModelTreeView, IConnectionTree
    {
        private readonly ConnectionTreeDragAndDropHandler _dragAndDropHandler = new();
        private readonly PuttySessionsManager _puttySessionsManager = PuttySessionsManager.Instance;
        private readonly StatusImageList _statusImageList = new();
        private ThemeManager _themeManager;

        private readonly ConnectionTreeSearchTextFilter _connectionTreeSearchTextFilter = new();

        // Folders the search filter expanded to reveal matches; collapsed again when the filter is cleared.
        private readonly HashSet<ContainerInfo> _containersExpandedByFilter = new();

        // ContainerInfo.IsExpanded is saved to the connections file, and changing it counts as an
        // edit (save + rolling backup when saving on edit). Expansion done only to show search
        // results must not touch it, or every keystroke in the search box rewrites the file.
        private bool _filterIsChangingExpansion;

        private bool _nodeInEditMode;
        private bool _allowEdit;
        private ConnectionContextMenu _contextMenu;
        private ConnectionTreeModel _connectionTreeModel;
        private ISlowClickRenameHandler? _slowClickRenameHandler;

        // Number of direct children currently allowed to be shown for a container
        // that is mid-animation. Containers not present in this dictionary show
        // all of their children (the normal, non-animated state).
        private readonly Dictionary<ContainerInfo, int> _revealLimits = new();

        // Containers currently animating. Value is true while expanding (growing
        // the reveal limit towards the full child count) and false while
        // collapsing (shrinking the reveal limit towards zero).
        private readonly Dictionary<ContainerInfo, bool> _activeAnimations = new();
        private readonly Dictionary<ContainerInfo, Stopwatch> _animationStopwatches = new();

        // Guards against our own programmatic Collapse() call (issued once the
        // shrink animation reaches zero) being cancelled a second time by
        // ConnectionTree_Collapsing.
        private readonly HashSet<ContainerInfo> _collapseFinalizing = new();

        private const int MaxAnimationDurationMs = 180;
        private const int MinRowsPerTick = 1;
        private readonly Timer _expandCollapseAnimationTimer = new() { Interval = 15 };

        /// <summary>Gives the status that is shown at the icon of a connection. Null shows none.</summary>
        internal Func<ConnectionInfo, ServerStatus> ServerStatusOf
        {
            set => _statusImageList.StatusOf = value;
        }

        public ConnectionInfo SelectedNode => (ConnectionInfo)SelectedObject;

        public NodeSearcher NodeSearcher { get; private set; }

        public IConfirm<ConnectionInfo> NodeDeletionConfirmer { get; set; } = new AlwaysConfirmYes();

        public IEnumerable<IConnectionTreeDelegate> PostSetupActions { get; set; } = Array.Empty<IConnectionTreeDelegate>();

        public ITreeNodeClickHandler<ConnectionInfo> DoubleClickHandler { get; set; } = new TreeNodeCompositeClickHandler();

        public ITreeNodeClickHandler<ConnectionInfo> SingleClickHandler { get; set; } = new TreeNodeCompositeClickHandler();

        public ConnectionTreeModel ConnectionTreeModel
        {
            get { return _connectionTreeModel; }
            set
            {
                if (_connectionTreeModel == value)
                {
                    return;
                }
                
                UnregisterModelUpdateHandlers(_connectionTreeModel);
                _connectionTreeModel = value;
                PopulateTreeView(value);
            }
        }

        public ConnectionTree()
        {
            InitializeComponent();
            SetupConnectionTreeView();
            _themeManager = ThemeManager.getInstance();
            _themeManager.ThemeChanged += ThemeManagerOnThemeChanged;
            ApplyTheme();
            _expandCollapseAnimationTimer.Tick += ExpandCollapseAnimationTimer_Tick;
        }

        private void ThemeManagerOnThemeChanged()
        {
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            if (!_themeManager.ActiveAndExtended)
                return;

            ExtendedColorPalette themePalette = _themeManager.ActiveTheme.ExtendedPalette;

            BackColor = themePalette.getColor("TreeView_Background");
            ForeColor = themePalette.getColor("TreeView_Foreground");
            SelectedBackColor = themePalette.getColor("Treeview_SelectedItem_Active_Background");
            SelectedForeColor = themePalette.getColor("Treeview_SelectedItem_Active_Foreground");
            UnfocusedSelectedBackColor = themePalette.getColor("Treeview_SelectedItem_Inactive_Background");
            UnfocusedSelectedForeColor = themePalette.getColor("Treeview_SelectedItem_Inactive_Foreground");
            // A color of its own, because the default one is hard to see on a dark background.
            LineColor = HalfWay(BackColor, ForeColor);
            Invalidate();
        }

        private static Color HalfWay(Color a, Color b) =>
            Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // The list of PuTTY sessions lives as long as the program.
                UnregisterModelUpdateHandlers(_connectionTreeModel);
                components?.Dispose();
                _statusImageList?.Dispose();
                _slowClickRenameHandler?.Dispose();

                _themeManager.ThemeChanged -= ThemeManagerOnThemeChanged;

                _expandCollapseAnimationTimer.Tick -= ExpandCollapseAnimationTimer_Tick;
                _expandCollapseAnimationTimer.Dispose();
            }

            base.Dispose(disposing);
        }

        #region ConnectionTree Setup

        private void SetupConnectionTreeView()
        {
            SmallImageList = _statusImageList.ImageList;
            AddColumns(_statusImageList.ImageGetter);
            LinkModelToView();
            _contextMenu = new ConnectionContextMenu(this);
            ContextMenuStrip = _contextMenu;
            SetEventHandlers();
            SetupSlowClickRename();
        }

        internal void SetupSlowClickRename()
        {
            _slowClickRenameHandler?.Dispose();
            _slowClickRenameHandler = Settings.Default.SlowClickRenameEnabled
                ? new SlowClickRenameHandler(
                    new SlowClickRenameTimer(SystemInformation.DoubleClickTime),
                    RenameSelectedNode,
                    () => SelectedNode)
                : null;
        }

        private void AddColumns(Func<object, object> imageGetterDelegate)
        {
            Columns.Add(new NameColumn(imageGetterDelegate));
        }

        private void LinkModelToView()
        {
            ChildrenGetter = item => GetVisibleChildren(item as ContainerInfo);
        }

        /// <summary>
        /// Returns the children of the given container that should be displayed nested
        /// beneath it. Children flagged as <see cref="ContainerInfo.IsRootGroup"/> are
        /// excluded here because they are displayed flattened as top-level root peers instead.
        /// </summary>
        private static IReadOnlyCollection<ConnectionInfo> GetVisibleChildren(ContainerInfo container)
        {
            if (container == null)
                return Array.Empty<ConnectionInfo>();

            return container.Children
                             .Where(child => child is not ContainerInfo { IsRootGroup: true })
                             .ToList();
        }

        /// <summary>
        /// Returns the full set of objects that should be rendered as top-level roots in the
        /// tree: the model's own root nodes, plus any descendant container flagged as
        /// <see cref="ContainerInfo.IsRootGroup"/> (displayed flattened as an extra root).
        /// </summary>
        private static List<object> GetTreeRoots(ConnectionTreeModel model)
        {
            List<object> roots = new(model.RootNodes);

            foreach (ContainerInfo rootNode in model.RootNodes)
            {
                roots.AddRange(GetRootGroupsRecursive(rootNode));
            }

            return roots;
        }

        private static IEnumerable<ContainerInfo> GetRootGroupsRecursive(ContainerInfo container)
        {
            foreach (ConnectionInfo child in container.Children)
            {
                if (child is not ContainerInfo childContainer)
                    continue;

                if (childContainer.IsRootGroup)
                    yield return childContainer;

                foreach (ContainerInfo nested in GetRootGroupsRecursive(childContainer))
                    yield return nested;
            }
        }

        private void SetEventHandlers()
        {
            Expanding += ConnectionTree_Expanding;
            Collapsing += ConnectionTree_Collapsing;
            Collapsed += (sender, args) =>
            {
                if (args.Model is not ContainerInfo container) return;
                if (!_filterIsChangingExpansion)
                    container.IsExpanded = false;
                AutoResizeNameColumn();
            };
            Expanded += (sender, args) =>
            {
                if (args.Model is not ContainerInfo container) return;
                if (!_filterIsChangingExpansion)
                    container.IsExpanded = true;
                AutoResizeNameColumn();
            };
            SelectionChanged += TvConnections_AfterSelect;
            MouseDoubleClick += OnMouse_DoubleClick;
            MouseClick += OnMouse_SingleClick;
            CellToolTipShowing += TvConnections_CellToolTipShowing;
            ModelCanDrop += _dragAndDropHandler.HandleEvent_ModelCanDrop;
            ModelDropped += _dragAndDropHandler.HandleEvent_ModelDropped;
            CellEditStarting += OnCellEditStarting;
            CellEditFinishing += OnCellEditFinishing;
            FormatCell += ConnectionTree_FormatCell;
        }

        /// <summary>
        /// Instead of letting the branch insert all of its children at once,
        /// start with a single child visible and grow the reveal limit on a
        /// timer so children slide into view progressively.
        /// </summary>
        private void ConnectionTree_Expanding(object sender, TreeBranchCancelEventArgs e)
        {
            if (!ExpandCollapseAnimationsAllowed)
                return;

            if (e.Model is not ContainerInfo container || container.Children.Count == 0)
                return;

            // The tree raises Expanding before it knows whether Expand() will no-op.
            // Skip animation state changes for already-expanded branches.
            if (IsExpanded(container))
                return;

            _revealLimits[container] = Math.Min(1, container.Children.Count);
            _activeAnimations[container] = true;
            _animationStopwatches[container] = Stopwatch.StartNew();
            StartAnimationTimerIfNeeded();
        }

        /// <summary>
        /// Cancels the default (instant) collapse and instead shrinks the
        /// reveal limit down to zero on a timer, so children disappear
        /// progressively before the branch is actually collapsed.
        /// </summary>
        private void ConnectionTree_Collapsing(object sender, TreeBranchCancelEventArgs e)
        {
            if (e.Model is not ContainerInfo container)
                return;

            // This is our own programmatic Collapse() call, issued once the
            // shrink animation has finished. Let it proceed normally.
            if (_collapseFinalizing.Remove(container))
                return;

            if (!ExpandCollapseAnimationsAllowed || container.Children.Count == 0)
                return;

            e.Cancel = true;

            _revealLimits[container] = _revealLimits.TryGetValue(container, out int currentLimit)
                ? Math.Min(currentLimit, container.Children.Count)
                : container.Children.Count;
            _activeAnimations[container] = false;
            _animationStopwatches[container] = Stopwatch.StartNew();
            StartAnimationTimerIfNeeded();
        }

        /// <summary>
        /// Determines whether the connection tree's expand/collapse animation
        /// should run. Disabled when the user has High Contrast mode enabled
        /// (a signal that reduced/no motion effects are preferred), or when
        /// the user has turned off connection tree animations in
        /// Options > Appearance.
        /// </summary>
        private static bool ExpandCollapseAnimationsAllowed =>
            !SystemInformation.HighContrast &&
            SystemInformation.IsMenuAnimationEnabled &&
            Properties.OptionsAppearancePage.Default.EnableConnectionTreeAnimations;

        private void StartAnimationTimerIfNeeded()
        {
            if (!_expandCollapseAnimationTimer.Enabled)
                _expandCollapseAnimationTimer.Start();
        }

        private void ExpandCollapseAnimationTimer_Tick(object sender, EventArgs e)
        {
            if (_activeAnimations.Count == 0)
            {
                _expandCollapseAnimationTimer.Stop();
                return;
            }

            List<ContainerInfo> finishedExpansions = new();
            List<ContainerInfo> finishedCollapses = new();

            foreach (KeyValuePair<ContainerInfo, bool> entry in _activeAnimations)
            {
                AdvanceContainerAnimation(entry.Key, entry.Value, finishedExpansions, finishedCollapses);
            }

            FinalizeFinishedExpansions(finishedExpansions);
            FinalizeFinishedCollapses(finishedCollapses);

            if (_activeAnimations.Count == 0)
            {
                AutoResizeNameColumn();
                _expandCollapseAnimationTimer.Stop();
            }
        }

        /// <summary>
        /// Advances the reveal limit for a single container by one animation tick and
        /// records the container as finished if its expansion or collapse has completed.
        /// </summary>
        private void AdvanceContainerAnimation(ContainerInfo container, bool isExpanding,
            List<ContainerInfo> finishedExpansions, List<ContainerInfo> finishedCollapses)
        {
            int totalChildren = container.Children.Count;
            int currentLimit = _revealLimits.TryGetValue(container, out int limit) ? limit : 0;

            int rowsToAdvance = CalculateRowsPerTick(container, totalChildren, currentLimit, isExpanding);

            if (isExpanding)
            {
                currentLimit = Math.Min(totalChildren, currentLimit + rowsToAdvance);
                _revealLimits[container] = currentLimit;
                RefreshObject(container);

                if (currentLimit >= totalChildren)
                    finishedExpansions.Add(container);
            }
            else
            {
                currentLimit = Math.Max(0, currentLimit - rowsToAdvance);
                _revealLimits[container] = currentLimit;
                RefreshObject(container);

                if (currentLimit <= 0)
                    finishedCollapses.Add(container);
            }
        }

        private void FinalizeFinishedExpansions(List<ContainerInfo> finishedExpansions)
        {
            foreach (ContainerInfo container in finishedExpansions)
            {
                _activeAnimations.Remove(container);
                _revealLimits.Remove(container);
                _animationStopwatches.Remove(container);
                RefreshObject(container);
            }
        }

        private void FinalizeFinishedCollapses(List<ContainerInfo> finishedCollapses)
        {
            foreach (ContainerInfo container in finishedCollapses)
            {
                _activeAnimations.Remove(container);
                _collapseFinalizing.Add(container);
                Collapse(container);
                _revealLimits.Remove(container);
                _animationStopwatches.Remove(container);
            }
        }

        private int CalculateRowsPerTick(ContainerInfo container, int totalChildren, int currentLimit, bool isExpanding)
        {
            if (!_animationStopwatches.TryGetValue(container, out Stopwatch stopwatch))
            {
                stopwatch = Stopwatch.StartNew();
                _animationStopwatches[container] = stopwatch;
            }

            int elapsedMs = (int)Math.Min(stopwatch.ElapsedMilliseconds, MaxAnimationDurationMs);
            int ticksRemaining = Math.Max(1, (MaxAnimationDurationMs - elapsedMs + _expandCollapseAnimationTimer.Interval - 1) / _expandCollapseAnimationTimer.Interval);
            int remainingRows = isExpanding
                ? Math.Max(0, totalChildren - currentLimit)
                : currentLimit;

            if (remainingRows <= 0)
                return MinRowsPerTick;

            return Math.Max(MinRowsPerTick, (int)Math.Ceiling(remainingRows / (double)ticksRemaining));
        }

        /// <summary>
        /// Resizes the column with the names to ensure that all content is shown
        /// </summary>
        private void AutoResizeNameColumn()
        {
            if (InvokeRequired)
            {
                Invoke(AutoResizeNameColumn);
                return;
            }

            // The rows are about to change again, and the width follows then.
            if (RowUpdatesAreSuspended)
                return;

            const int padding = 14;
            ResizeColumnToRows(padding);
        }

        private void PopulateTreeView(ConnectionTreeModel newModel)
        {
            // Without a window, Invoke fails and changes from other threads are not noticed as such.
            if (!IsHandleCreated)
                CreateHandle();
            SetObjects(GetTreeRoots(newModel));
            // The list before this one must not stay in memory. A shared database is loaded again after every change.
            HashSet<object> present = ForgetRemovedBranches();
            _containersExpandedByFilter.RemoveWhere(container => !present.Contains(container));
            _connectionTreeSearchTextFilter.SpecialInclusionList.RemoveAll(node => !present.Contains(node));
            RegisterModelUpdateHandlers(newModel);
            NodeSearcher = new NodeSearcher(newModel);
            ExecutePostSetupActions();
            AutoResizeNameColumn();
        }

        /// <summary>
        /// Recomputes the flattened root list (model root nodes + any IsRootGroup-flagged
        /// descendants) and re-applies it to the tree, preserving expand/selection state.
        /// </summary>
        private void RefreshTreeRoots()
        {
            SetObjects(GetTreeRoots(ConnectionTreeModel));
            AutoResizeNameColumn();
        }

        internal void RefreshVisibleRoots()
        {
            RefreshTreeRoots();
        }

        private void RegisterModelUpdateHandlers(ConnectionTreeModel newModel)
        {
            _puttySessionsManager.PuttySessionsCollectionChanged += OnPuttySessionsCollectionChanged;
            newModel.CollectionChanged += HandleCollectionChanged;
            newModel.PropertyChanged += HandleCollectionPropertyChanged;
        }

        private void UnregisterModelUpdateHandlers(ConnectionTreeModel oldConnectionTreeModel)
        {
            _puttySessionsManager.PuttySessionsCollectionChanged -= OnPuttySessionsCollectionChanged;

            if (oldConnectionTreeModel == null)
                return;

            oldConnectionTreeModel.CollectionChanged -= HandleCollectionChanged;
            oldConnectionTreeModel.PropertyChanged -= HandleCollectionPropertyChanged;
        }

        private void OnPuttySessionsCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            RefreshObjects(GetRootPuttyNodes().ToList());
        }

        private void HandleCollectionPropertyChanged(object sender, PropertyChangedEventArgs propertyChangedEventArgs)
        {
            // for some reason property changed events are getting triggered twice for each changed property. should be just once. cant find source of duplication
            string property = propertyChangedEventArgs.PropertyName;

            if (property == nameof(ContainerInfo.IsRootGroup))
            {
                RefreshTreeRoots();
                return;
            }

            if (property != nameof(ConnectionInfo.Name)
             && property != nameof(ConnectionInfo.OpenConnections)
             && property != nameof(ConnectionInfo.Icon))
            {
                return;
            }

            if (sender is not ConnectionInfo senderAsConnectionInfo)
                return;

            RefreshObject(senderAsConnectionInfo);
            AutoResizeNameColumn();
        }

        private void ExecutePostSetupActions()
        {
            foreach (IConnectionTreeDelegate action in PostSetupActions)
            {
                action.Execute(this);
            }
        }

        #endregion

        #region ConnectionTree Behavior

        public RootNodeInfo GetRootConnectionNode()
        {
            return (RootNodeInfo)ConnectionTreeModel.RootNodes.First(item => item is RootNodeInfo);
        }

        public new void Invoke(Action action)
        {
            Invoke((Delegate)action);
        }

        public void InvokeExpand(object model)
        {
            Invoke(() => ExpandWithoutAnimation(model));
        }

        internal void ExpandWithoutAnimation(object model)
        {
            if (model is ContainerInfo container)
            {
                _activeAnimations.Remove(container);
                _revealLimits.Remove(container);
                _animationStopwatches.Remove(container);
            }

            Expand(model);
        }

        public void InvokeRebuildAll(bool preserveState)
        {
            Invoke(() => RebuildAll(preserveState));
        }

        public IEnumerable<RootPuttySessionsNodeInfo> GetRootPuttyNodes()
        {
            return Objects.OfType<RootPuttySessionsNodeInfo>();
        }

        public void AddConnection()
        {
            try
            {
                AddNode(new ConnectionInfo());
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("UI.Window.Tree.AddConnection() failed.", ex);
            }
        }

        public void AddFolder()
        {
            try
            {
                AddNode(new ContainerInfo());
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ErrorAddFolderFailed, ex);
            }
        }

        /// <summary>
        /// Creates a new top-level root group, displayed as a peer of the main "Connections"
        /// root node (similar to server groups in SSMS). The group is still stored as a real
        /// child of the main root node so existing save/load logic is unaffected.
        /// </summary>
        public void AddRoot()
        {
            try
            {
                ContainerInfo newRoot = new() { IsRootGroup = true };

                // the new node will survive filtering if filtering is active
                _connectionTreeSearchTextFilter.SpecialInclusionList.Add(newRoot);

                DefaultConnectionInfo.Instance.SaveTo(newRoot);
                DefaultConnectionInheritance.Instance.SaveTo(newRoot.Inheritance);

                newRoot.SetParent(GetRootConnectionNode());

                SelectObject(newRoot, true);
                EnsureModelVisible(newRoot);
                BeginRename();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ErrorAddFolderFailed, ex);
            }
        }

        private void AddNode(ConnectionInfo newNode)
        {
            if (SelectedNode?.GetTreeNodeType() == TreeNodeType.PuttyRoot ||
                SelectedNode?.GetTreeNodeType() == TreeNodeType.PuttySession)
                return;

            // the new node will survive filtering if filtering is active
            _connectionTreeSearchTextFilter.SpecialInclusionList.Add(newNode);

            // use root node if no node is selected
            ConnectionInfo parentNode = SelectedNode ?? GetRootConnectionNode();
            DefaultConnectionInfo.Instance.SaveTo(newNode);
            DefaultConnectionInheritance.Instance.SaveTo(newNode.Inheritance);
            ContainerInfo selectedContainer = parentNode as ContainerInfo;
            ContainerInfo parent = selectedContainer ?? parentNode?.Parent;
            newNode.SetParent(parent);
            ExpandWithoutAnimation(parent);
            SelectObject(newNode, true);
            EnsureModelVisible(newNode);
            BeginRename();
        }

        public void DuplicateSelectedNode()
        {
            if (SelectedNode == null)
                return;

            TreeNodeType selectedNodeType = SelectedNode.GetTreeNodeType();
            if (selectedNodeType != TreeNodeType.Connection && selectedNodeType != TreeNodeType.Container)
                return;

            ConnectionInfo newNode = SelectedNode.Clone();
            SelectedNode.Parent.AddChildBelow(newNode, SelectedNode);
            newNode.Parent.SetChildBelow(newNode, SelectedNode);
        }

        public void RenameSelectedNode()
        {
            if (SelectedItem == null) return;
            _slowClickRenameHandler?.Cancel();
            BeginRename();
        }

        // The editor of the tree lies over the text as drawn. The label edit box of Windows is
        // placed without the expander and showed the old name behind it (#3247).
        private void BeginRename()
        {
            if (SelectedItem == null) return;
            _allowEdit = true;
            StartCellEdit(SelectedItem, 0);
        }

        public void DeleteSelectedNode()
        {
            if (SelectedNode is RootNodeInfo || SelectedNode is PuttySessionInfo) return;
            if (!NodeDeletionConfirmer.Confirm(SelectedNode)) return;
            ConnectionTreeModel.DeleteNode(SelectedNode);
        }

        /// <summary>
        /// Copies the Hostname of the selected connection (or the Name of
        /// the selected container) to the given <see cref="IClipboard"/>.
        /// </summary>
        /// <param name="clipboard"></param>
        public void CopyHostnameSelectedNode(IClipboard clipboard)
        {
            if (SelectedNode == null)
                return;

            string textToCopy = SelectedNode.IsContainer ? SelectedNode.Name : SelectedNode.Hostname;

            if (string.IsNullOrEmpty(textToCopy))
                return;

            clipboard.SetText(textToCopy);
        }

        public void SortRecursive(ConnectionInfo sortTarget, ListSortDirection sortDirection)
        {
            sortTarget ??= GetRootConnectionNode();

            Runtime.ConnectionsService.BeginBatchingSaves();

            if (sortTarget is ContainerInfo sortTargetAsContainer)
                sortTargetAsContainer.SortRecursive(sortDirection);
            else
                SelectedNode.Parent.SortRecursive(sortDirection);

            Runtime.ConnectionsService.EndBatchingSaves();
        }

        /// <summary>
        /// Expands all tree objects and recalculates the
        /// column widths.
        /// </summary>
        public override void ExpandAll()
        {
            base.ExpandAll();
            AutoResizeNameColumn();
        }

        /// <summary>
        /// Filters tree items based on the given <see cref="filterText"/>
        /// </summary>
        /// <param name="filterText">The text to filter by</param>
        public void ApplyFilter(string filterText)
        {
            _connectionTreeSearchTextFilter.FilterText = filterText;
            SuspendRowUpdates();
            try
            {
                ExpandAncestorsOfFilterMatches();
                UseFiltering = true;
                ModelFilter = _connectionTreeSearchTextFilter;
            }
            finally
            {
                ResumeRowUpdates();
            }

            AutoResizeNameColumn();
            SelectFirstMatchIfNothingIsSelected();
        }

        // Enter in the search box opens the selected connection, and the filter can have hidden the one selected before.
        private void SelectFirstMatchIfNothingIsSelected()
        {
            if (SelectedObjects.Count > 0)
                return;

            ConnectionInfo match = FilteredObjects.OfType<ConnectionInfo>()
                                                  .FirstOrDefault(node => !node.IsContainer && _connectionTreeSearchTextFilter.Filter(node));
            if (match == null)
                return;
            SelectObject(match, true);
            EnsureModelVisible(match);
        }

        /// <summary>
        /// Removes all item filtering from the connection tree
        /// </summary>
        public void RemoveFilter()
        {
            SuspendRowUpdates();
            try
            {
                UseFiltering = false;
                ModelFilter = null;
                CollapseContainersExpandedByFilter();
            }
            finally
            {
                ResumeRowUpdates();
            }

            AutoResizeNameColumn();
        }

        /// <summary>
        /// The filter does not expand folders, so matches inside collapsed folders would stay hidden.
        /// Expand every folder on the path to a match so the user can see it
        /// and where it lives.
        /// </summary>
        private void ExpandAncestorsOfFilterMatches()
        {
            if (ConnectionTreeModel == null) return;

            HashSet<ContainerInfo> containersToExpand = [];
            foreach (ConnectionInfo node in ConnectionTreeModel.GetRecursiveChildList())
            {
                if (!_connectionTreeSearchTextFilter.Filter(node)) continue;

                for (ContainerInfo parent = node.Parent; parent != null; parent = parent.Parent)
                {
                    if (!IsExpanded(parent))
                        containersToExpand.Add(parent);
                }
            }

            if (containersToExpand.Count == 0) return;

            _filterIsChangingExpansion = true;
            try
            {
                // expand outermost folders first so each child branch exists when it is expanded
                foreach (ContainerInfo container in containersToExpand.OrderBy(GetDepth))
                {
                    ExpandWithoutAnimation(container);
                    _containersExpandedByFilter.Add(container);
                }
            }
            finally
            {
                _filterIsChangingExpansion = false;
            }
        }

        /// <summary>
        /// Returns folders that were opened only to reveal filter matches to
        /// their previous collapsed state, so searching does not permanently
        /// change (and save) the user's tree layout.
        /// </summary>
        private void CollapseContainersExpandedByFilter()
        {
            if (_containersExpandedByFilter.Count == 0) return;

            _filterIsChangingExpansion = true;
            try
            {
                // collapse innermost folders first so each branch is still visible when collapsed
                foreach (ContainerInfo container in _containersExpandedByFilter.OrderByDescending(GetDepth).ToList())
                {
                    if (!IsExpanded(container)) continue;

                    // skip the collapse animation; it would run for every folder at once
                    _collapseFinalizing.Add(container);
                    Collapse(container);
                }
            }
            finally
            {
                _filterIsChangingExpansion = false;
            }

            _containersExpandedByFilter.Clear();
        }

        private static int GetDepth(ConnectionInfo node)
        {
            int depth = 0;
            for (ContainerInfo parent = node.Parent; parent != null; parent = parent.Parent)
                depth++;
            return depth;
        }

        private void HandleCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
        {
            if (InvokeRequired)
            {
                Invoke(() => HandleCollectionChanged(sender, args));
                return;
            }

            SuspendRowUpdates();
            try
            {
                if (CollectionChangeAffectsRootGroups(args))
                    RefreshTreeRoots();
                RefreshObject(sender);
            }
            finally
            {
                ResumeRowUpdates();
            }

            AutoResizeNameColumn();
        }

        private static bool CollectionChangeAffectsRootGroups(NotifyCollectionChangedEventArgs args)
        {
            return ContainsRootGroup(args.NewItems) || ContainsRootGroup(args.OldItems);
        }

        private static bool ContainsRootGroup(System.Collections.IList items)
        {
            if (items == null)
                return false;

            foreach (object item in items)
            {
                if (item is ContainerInfo { IsRootGroup: true })
                    return true;
            }

            return false;
        }

        protected override void UpdateFiltering()
        {
            base.UpdateFiltering();
            AutoResizeNameColumn();
        }

        private void TvConnections_AfterSelect(object sender, EventArgs e)
        {
            try
            {
                _slowClickRenameHandler?.CancelIfDifferentNode(SelectedNode);
                AppWindows.ConfigForm.SelectedTreeNode = SelectedNode;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("tvConnections_AfterSelect (UI.Window.ConnectionTreeWindow) failed", ex);
            }
        }

        private void OnMouse_DoubleClick(object sender, MouseEventArgs mouseEventArgs)
        {
            if (mouseEventArgs.Clicks < 2) return;
            if (GetModelObjectAt(mouseEventArgs.X, mouseEventArgs.Y) is not ConnectionInfo clickedNode) return;
            _slowClickRenameHandler?.Cancel();
            DoubleClickHandler.Execute(clickedNode);
        }

        private void OnMouse_SingleClick(object sender, MouseEventArgs mouseEventArgs)
        {
            if (mouseEventArgs.Clicks > 1) return;
            if (GetModelObjectAt(mouseEventArgs.X, mouseEventArgs.Y) is not ConnectionInfo clickedNode) return;
            _slowClickRenameHandler?.Execute(clickedNode);
            SingleClickHandler.Execute(clickedNode);
        }

        private void TvConnections_CellToolTipShowing(object sender, CellToolTipEventArgs e)
        {
            try
            {
                if (!Properties.OptionsAppearancePage.Default.ShowDescriptionTooltipsInTree)
                {
                    // setting text to null prevents the tooltip from being shown
                    e.Text = null;
                    return;
                }

                ConnectionInfo nodeProducingTooltip = (ConnectionInfo)e.Model;
                e.Text = nodeProducingTooltip.Description;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(
                                                                "tvConnections_MouseMove (UI.Window.ConnectionTreeWindow) failed",
                                                                ex);
            }
        }

        private void OnCellEditStarting(object sender, CellEditEventArgs e)
        {
            if (_nodeInEditMode)
                return;

            if (!_allowEdit || e.RowObject is PuttySessionInfo || e.RowObject is RootPuttySessionsNodeInfo)
            {
                e.Cancel = true;
                _allowEdit = false;
                return;
            }

            _nodeInEditMode = true;
            _contextMenu?.DisableShortcutKeys();
        }

        private void ConnectionTree_FormatCell(object sender, FormatCellEventArgs e)
        {
            if (e.Model is not ConnectionInfo connectionInfo)
                return;

            string colorString = connectionInfo.Color;
            if (string.IsNullOrEmpty(colorString))
                return;

            try
            {
                System.Drawing.ColorConverter converter = new();
                System.Drawing.Color color = (System.Drawing.Color)converter.ConvertFromString(colorString);
                e.SubItem.ForeColor = color;
            }
            catch
            {
                // If color parsing fails, just ignore and use default color
            }
        }

        private void OnCellEditFinishing(object sender, CellEditEventArgs e)
        {
            if (!_nodeInEditMode)
                return;

            // e.Cancel is set when the user pressed Escape. Otherwise the name is applied here,
            // through RenameNode, instead of the tree writing it into the model directly.
            string newName = e.Cancel ? null : e.NewValue as string;
            e.Cancel = true;

            try
            {
                _contextMenu?.EnableShortcutKeys();
                if (e.RowObject is ConnectionInfo connectionInfo)
                {
                    ConnectionTreeModel.RenameNode(connectionInfo, newName);
                    RefreshObject(connectionInfo);
                }
                _nodeInEditMode = false;
                _allowEdit = false;
                _slowClickRenameHandler?.Cancel();
                // ensures that if we are filtering and a new item is added that doesn't match the filter, it will be filtered out
                _connectionTreeSearchTextFilter.SpecialInclusionList.Clear();
                UpdateFiltering();
                AppWindows.ConfigForm.SelectedTreeNode = SelectedNode;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("ConnectionTree.OnCellEditFinishing failed", ex);
            }
        }

        #endregion
    }
}