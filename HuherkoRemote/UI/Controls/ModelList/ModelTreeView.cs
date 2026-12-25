// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>
    /// A tree of objects. The visible branches are the rows of a virtual list, so Windows knows only
    /// their number and asks for the few that it draws: thousands of rows cost little.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class ModelTreeView : ModelListViewBase
    {
        /// <summary>How far each level is indented. The objects at the top are on level 1.</summary>
        public const int PixelsPerLevel = 17;

        private const int DropMargin = 3;
        private const int MaximumCachedItems = 1000;
        private const int MaximumCachedWidths = 50000;

        private sealed class Row(object model, Row parent, bool canExpand)
        {
            public object Model { get; } = model;
            public Row Parent { get; } = parent;
            public bool CanExpand { get; } = canExpand;
            public int Level { get; } = parent == null ? 1 : parent.Level + 1;
            public bool HasNextSibling { get; set; }
        }

        private readonly HashSet<object> _expanded = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<int, ModelListItem> _items = [];
        private readonly Dictionary<string, int> _textWidths = [];
        private readonly Timer _scrollTimer = new();
        private List<object> _roots = [];
        private List<Row> _rows = [];
        private Dictionary<object, int> _rowIndexes;
        private int _suspendedUpdates;
        private bool _updateIsPending;

        private bool _useFiltering;
        private IModelFilter _modelFilter;

        private IReadOnlyList<object> _draggedObjects;
        private ModelDropEventArgs _dropTarget;
        private int _dropRow = -1;
        private Point _dropPoint;
        private int _scrollDirection;
        private long _lastScroll;

        public ModelTreeView()
        {
            VirtualMode = true;
            ShowGroups = false;
            _scrollTimer.Tick += ScrollTimer_Tick;
        }

        /// <summary>Returns the children of an object. An object without children cannot be expanded.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<object, IReadOnlyCollection<object>> ChildrenGetter { get; set; } = _ => [];

        [DefaultValue(typeof(Color), "GrayText")]
        public Color LineColor { get; set; } = SystemColors.GrayText;

        /// <summary>Whether the user can drag the selected rows.</summary>
        [DefaultValue(false)]
        public bool AllowRowDrag { get; set; }

        /// <summary>Raised also for branches that are already expanded.</summary>
        public event EventHandler<TreeBranchCancelEventArgs> Expanding;

        public event EventHandler<TreeBranchEventArgs> Expanded;
        public event EventHandler<TreeBranchCancelEventArgs> Collapsing;
        public event EventHandler<TreeBranchEventArgs> Collapsed;

        /// <summary>Asks whether the dragged rows can be dropped at the place under the mouse.</summary>
        public event EventHandler<ModelDropEventArgs> ModelCanDrop;

        public event EventHandler<ModelDropEventArgs> ModelDropped;

        #region Rows

        /// <summary>The objects at the top of the tree.</summary>
        [Browsable(false)]
        public IEnumerable<object> Objects => _roots;

        /// <summary>The objects of all rows: those in expanded branches that the filter lets through.</summary>
        [Browsable(false)]
        public IEnumerable<object> FilteredObjects => _rows.Select(row => row.Model);

        public override int GetItemCount() => _rows.Count;

        public override object GetModelObject(int index) => index >= 0 && index < _rows.Count ? _rows[index].Model : null;

        public override int IndexOf(object modelObject)
        {
            if (modelObject == null)
                return -1;

            if (_rowIndexes == null)
            {
                _rowIndexes = new Dictionary<object, int>(_rows.Count, ReferenceEqualityComparer.Instance);
                for (int i = 0; i < _rows.Count; i++)
                    _rowIndexes[_rows[i].Model] = i;
            }

            return _rowIndexes.GetValueOrDefault(modelObject, -1);
        }

        /// <summary>Shows other objects at the top. The selection and the expanded branches stay.</summary>
        public void SetObjects(IEnumerable<object> roots)
        {
            if (InvokeRequired)
            {
                Invoke(() => SetObjects(roots));
                return;
            }

            _roots = roots.ToList();
            UpdateRows();
        }

        /// <summary>
        /// Forgets which branches were expanded if they are no longer in the tree. Otherwise they stay in memory as long as
        /// the tree, with everything they lead to.
        /// </summary>
        /// <returns>All objects of the tree, also those in collapsed branches.</returns>
        protected HashSet<object> ForgetRemovedBranches()
        {
            HashSet<object> present = new(ReferenceEqualityComparer.Instance);
            foreach (object root in _roots)
                Add(root);
            _expanded.IntersectWith(present);
            return present;

            void Add(object model)
            {
                if (!present.Add(model))
                    return;
                foreach (object child in ChildrenGetter(model))
                    Add(child);
            }
        }

        public override void RefreshObjects(IEnumerable<object> modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke(UpdateRows);
                return;
            }

            UpdateRows();
        }

        public void RebuildAll(bool preserveState)
        {
            if (!preserveState)
            {
                _expanded.Clear();
                SelectedIndex = -1;
            }

            UpdateRows();
        }

        /// <summary>Puts off the update of the rows during several changes. Calls can be nested.</summary>
        protected void SuspendRowUpdates() => _suspendedUpdates++;

        protected void ResumeRowUpdates()
        {
            _suspendedUpdates--;
            if (_suspendedUpdates == 0 && _updateIsPending)
                UpdateRows();
        }

        protected bool RowUpdatesAreSuspended => _suspendedUpdates > 0;

        private void UpdateRows()
        {
            if (_suspendedUpdates > 0)
            {
                _updateIsPending = true;
                return;
            }

            _updateIsPending = false;
            List<Row> rows = [];
            HashSet<object> included = IsFiltering ? FindIncludedObjects() : null;
            AddRows(rows, _roots, null, included);
            _items.Clear();

            // Most updates only change a name or an icon.
            if (rows.Count == _rows.Count && !rows.Where((row, i) => !ReferenceEquals(row.Model, _rows[i].Model)).Any())
                _rows = rows;
            else
                ReplaceRows(rows);

            Invalidate();
        }

        // Windows remembers the selection as numbers of rows, which now belong to other objects.
        private void ReplaceRows(List<Row> rows)
        {
            IReadOnlyList<object> selected = IsHandleCreated ? SelectedObjects : [];
            object focused = GetFocusedObject();
            bool selectionHasChanged = false;

            SuspendSelectionEvents();
            BeginUpdate();
            try
            {
                if (selected.Count > 0)
                    SelectedIndices.Clear();
                _rows = rows;
                _rowIndexes = null;
                _items.Clear();
                VirtualListSize = rows.Count;
                if (IsHandleCreated)
                    selectionHasChanged = !RestoreSelection(selected, focused);
            }
            finally
            {
                EndUpdate();
                ResumeSelectionEvents(selectionHasChanged);
            }
        }

        private void AddRows(List<Row> rows, IEnumerable<object> models, Row parent, HashSet<object> included)
        {
            Row previous = null;
            foreach (object model in models)
            {
                if (included != null && !included.Contains(model))
                    continue;

                if (previous != null)
                    previous.HasNextSibling = true;
                IReadOnlyCollection<object> children = ChildrenGetter(model);
                Row row = new(model, parent, children.Count > 0);
                rows.Add(row);
                previous = row;
                if (row.CanExpand && _expanded.Contains(model))
                    AddRows(rows, children, row, included);
            }
        }

        protected override void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e)
        {
            base.OnRetrieveVirtualItem(e);
            if (e.ItemIndex < 0 || e.ItemIndex >= _rows.Count)
            {
                // Windows can still ask for a row that has just disappeared.
                e.Item = new ListViewItem();
                return;
            }

            if (!_items.TryGetValue(e.ItemIndex, out ModelListItem item))
            {
                Row row = _rows[e.ItemIndex];
                item = new ModelListItem(row.Model) { IndentCount = row.Level };
                FillItem(item);
                if (_items.Count >= MaximumCachedItems)
                    _items.Clear();
                _items[e.ItemIndex] = item;
            }

            e.Item = item;
        }

        /// <summary>Makes the first column as wide as its widest row.</summary>
        protected void ResizeColumnToRows(int padding)
        {
            if (_rows.Count == 0 || Columns.Count == 0)
                return;

            ModelListColumn column = (ModelListColumn)Columns[0];
            int width = _rows.Max(row => row.Level * PixelsPerLevel + GetTextWidth(column.GetText(row.Model)));
            width += (SmallImageList?.ImageSize.Width ?? 0) + padding;
            if (column.Width != width)
                column.Width = width;
        }

        // Measuring is slow, and this happens for every row after every change.
        private int GetTextWidth(string text)
        {
            if (_textWidths.TryGetValue(text, out int width))
                return width;

            if (_textWidths.Count >= MaximumCachedWidths)
                _textWidths.Clear();
            return _textWidths[text] = TextRenderer.MeasureText(text, Font).Width;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            _textWidths.Clear();
            base.OnFontChanged(e);
        }

        #endregion

        #region Filter

        [DefaultValue(false)]
        public bool UseFiltering
        {
            get => _useFiltering;
            set
            {
                if (_useFiltering == value)
                    return;
                _useFiltering = value;
                UpdateFiltering();
            }
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IModelFilter ModelFilter
        {
            get => _modelFilter;
            set
            {
                _modelFilter = value;
                UpdateFiltering();
            }
        }

        [Browsable(false)]
        public bool IsFiltering => UseFiltering && ModelFilter != null;

        /// <summary>Applies the filter again, for example because it has changed.</summary>
        protected virtual void UpdateFiltering() => UpdateRows();

        // An object is shown if it matches, or to show the way to a match below it.
        private HashSet<object> FindIncludedObjects()
        {
            HashSet<object> included = new(ReferenceEqualityComparer.Instance);
            foreach (object root in _roots)
                Include(root);
            return included;

            bool Include(object model)
            {
                bool matches = ModelFilter.Filter(model);
                foreach (object child in ChildrenGetter(model))
                    matches |= Include(child);
                if (matches)
                    included.Add(model);
                return matches;
            }
        }

        #endregion

        #region Branches

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IEnumerable ExpandedObjects
        {
            get => _expanded.ToList();
            set
            {
                _expanded.Clear();
                _expanded.UnionWith(value.Cast<object>());
                UpdateRows();
            }
        }

        public bool CanExpand(object modelObject) => modelObject != null && ChildrenGetter(modelObject).Count > 0;

        public bool IsExpanded(object modelObject) => modelObject != null && _expanded.Contains(modelObject);

        public IReadOnlyCollection<object> GetChildren(object modelObject) => ChildrenGetter(modelObject);

        public void ToggleExpansion(object modelObject)
        {
            if (IsExpanded(modelObject))
                Collapse(modelObject);
            else
                Expand(modelObject);
        }

        /// <summary>Expands a branch, even if it is not visible at the moment.</summary>
        public void Expand(object modelObject)
        {
            if (modelObject == null)
                return;

            TreeBranchCancelEventArgs args = new(modelObject);
            Expanding?.Invoke(this, args);
            if (args.Cancel || !CanExpand(modelObject) || !_expanded.Add(modelObject))
                return;

            UpdateRows();
            Expanded?.Invoke(this, new TreeBranchEventArgs(modelObject));
            ShowChildren(modelObject);
        }

        public void Collapse(object modelObject)
        {
            if (modelObject == null)
                return;

            TreeBranchCancelEventArgs args = new(modelObject);
            Collapsing?.Invoke(this, args);
            if (args.Cancel || !_expanded.Remove(modelObject))
                return;

            UpdateRows();
            Collapsed?.Invoke(this, new TreeBranchEventArgs(modelObject));
        }

        public virtual void ExpandAll()
        {
            TreeBranchCancelEventArgs args = new(null);
            Expanding?.Invoke(this, args);
            if (args.Cancel)
                return;

            foreach (object root in _roots)
                AddBranch(root);
            UpdateRows();
            Expanded?.Invoke(this, new TreeBranchEventArgs(null));

            void AddBranch(object model)
            {
                IReadOnlyCollection<object> children = ChildrenGetter(model);
                if (children.Count > 0)
                    _expanded.Add(model);
                foreach (object child in children)
                    AddBranch(child);
            }
        }

        public void CollapseAll()
        {
            TreeBranchCancelEventArgs args = new(null);
            Collapsing?.Invoke(this, args);
            if (args.Cancel)
                return;

            _expanded.Clear();
            UpdateRows();
            Collapsed?.Invoke(this, new TreeBranchEventArgs(null));
        }

        // Scrolls so that as many rows as possible of a branch are visible that was just expanded.
        private void ShowChildren(object modelObject)
        {
            int index = IndexOf(modelObject);
            if (index <= 0 || RowUpdatesAreSuspended || !IsHandleCreated)
                return;

            int last = index;
            while (last + 1 < _rows.Count && _rows[last + 1].Level > _rows[index].Level)
                last++;

            if (last - index < ListViewNative.CountPerPage(this))
                EnsureVisible(last);
            else
                TopItem = Items[index];
        }

        #endregion

        #region Input

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) is Keys.Left or Keys.Right || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Left or Keys.Right && FocusedItem is ModelListItem focused && IndexOf(focused.RowObject) is int index and >= 0)
            {
                Row row = _rows[index];
                bool isExpanded = row.CanExpand && IsExpanded(row.Model);
                if (e.KeyCode == Keys.Left)
                {
                    if (isExpanded)
                        Collapse(row.Model);
                    else if (row.Parent != null)
                        MoveTo(row.Parent.Model);
                }
                else if (!isExpanded)
                    Expand(row.Model);
                else if (index + 1 < _rows.Count && _rows[index + 1].Parent == row)
                    MoveTo(_rows[index + 1].Model);

                // Windows would scroll the list sideways.
                e.Handled = true;
            }

            base.OnKeyDown(e);
        }

        private void MoveTo(object modelObject)
        {
            SelectObject(modelObject, true);
            EnsureModelVisible(modelObject);
        }

        protected override bool HandleLeftClick(Point point)
        {
            (int index, _) = CellAt(point);
            if (index < 0 || !_rows[index].CanExpand)
                return base.HandleLeftClick(point);

            int left = GetItemRect(index).Left + (_rows[index].Level - 1) * PixelsPerLevel;
            if (point.X < left || point.X >= left + PixelsPerLevel)
                return base.HandleLeftClick(point);

            ToggleExpansion(_rows[index].Model);
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            // Colors can change without an event. The rows are read anew for every drawing.
            if (m.Msg == ListViewNative.WM_PAINT)
                _items.Clear();

            base.WndProc(ref m);
        }

        #endregion

        #region Drawing

        protected override Rectangle GetContentBounds(int row, int column, Rectangle cellBounds)
        {
            if (column > 0)
                return base.GetContentBounds(row, column, cellBounds);

            int indent = _rows[row].Level * PixelsPerLevel;
            cellBounds.X += indent;
            cellBounds.Width -= indent;
            return cellBounds;
        }

        // The column is only as wide as the names, and a new name can be longer.
        protected override Rectangle GetEditorBounds(ModelListItem item, int columnIndex, int height)
        {
            Rectangle bounds = base.GetEditorBounds(item, columnIndex, height);
            // The text box has less space before its text than a row has.
            bounds.X += 2;
            bounds.Width = Math.Max(50, ClientSize.Width - bounds.X);
            return bounds;
        }

        protected override void DrawCell(Graphics graphics, ModelListItem item, int row, int column, Rectangle bounds, bool selected)
        {
            if (row >= _rows.Count)
                return;

            if (column == 0)
                DrawBranch(graphics, _rows[row], row, bounds);
            base.DrawCell(graphics, item, row, column, bounds, selected);
        }

        private void DrawBranch(Graphics graphics, Row row, int index, Rectangle bounds)
        {
            Rectangle glyph = new(bounds.X + (row.Level - 1) * PixelsPerLevel, bounds.Y + (bounds.Height - PixelsPerLevel) / 2,
                PixelsPerLevel, PixelsPerLevel);
            int x = glyph.X + PixelsPerLevel / 2;
            int y = glyph.Y + PixelsPerLevel / 2;

            using (Pen pen = new(LineColor) { DashStyle = DashStyle.Dot })
            {
                // Smoothing turns the dots into a fine, light line.
                graphics.SmoothingMode = SmoothingMode.HighQuality;
                graphics.DrawLine(pen, x, y, glyph.Right, y);
                if (index > 0)
                    graphics.DrawLine(pen, x, bounds.Top, x, y);
                if (row.HasNextSibling)
                    graphics.DrawLine(pen, x, y, x, bounds.Bottom);

                for (Row ancestor = row.Parent; ancestor != null; ancestor = ancestor.Parent)
                {
                    x -= PixelsPerLevel;
                    if (ancestor.HasNextSibling)
                        graphics.DrawLine(pen, x, bounds.Top, x, bounds.Bottom);
                }

                graphics.SmoothingMode = SmoothingMode.Default;
            }

            if (row.CanExpand)
                DrawGlyph(graphics, glyph, IsExpanded(row.Model));
        }

        private static void DrawGlyph(Graphics graphics, Rectangle bounds, bool isExpanded)
        {
            if (Application.RenderWithVisualStyles)
            {
                VisualStyleRenderer renderer = new(isExpanded ? VisualStyleElement.TreeView.Glyph.Opened : VisualStyleElement.TreeView.Glyph.Closed);
                renderer.DrawBackground(graphics, bounds);
                return;
            }

            // Without visual styles, for example with high contrast, Windows has no sign for this.
            Rectangle box = new(bounds.X + bounds.Width / 2 - 4, bounds.Y + bounds.Height / 2 - 4, 8, 8);
            graphics.FillRectangle(SystemBrushes.Window, box);
            graphics.DrawRectangle(SystemPens.WindowText, box);
            graphics.DrawLine(SystemPens.WindowText, box.X + 2, box.Y + 4, box.Right - 2, box.Y + 4);
            if (!isExpanded)
                graphics.DrawLine(SystemPens.WindowText, box.X + 4, box.Y + 2, box.X + 4, box.Bottom - 2);
        }

        protected override void DrawForeground(Graphics graphics, IReadOnlyList<Rectangle> drawnCells)
        {
            base.DrawForeground(graphics, drawnCells);
            if (_dropTarget == null)
                return;

            if (_dropTarget.EnableFeedback && _dropRow >= 0 && _dropRow < _rows.Count)
                DrawDropTarget(graphics);
            if (!string.IsNullOrEmpty(_dropTarget.InfoMessage))
                DrawDropMessage(graphics, _dropTarget.InfoMessage);
        }

        private void DrawDropTarget(Graphics graphics)
        {
            Rectangle row = GetContentBounds(_dropRow, 0, GetCellBounds(_dropRow, 0));
            Color color = _dropTarget.FeedbackColor;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using Pen pen = new(color, 3);
            if (_dropTarget.DropTargetLocation == DropTargetLocation.Item)
            {
                Size corner = new(5, 5);
                using SolidBrush brush = new(Color.FromArgb(48, color));
                graphics.FillRoundedRectangle(brush, row, corner);
                graphics.DrawRoundedRectangle(pen, row, corner);
                return;
            }

            // A line with a mark at each end shows the place between two rows.
            int y = _dropTarget.DropTargetLocation == DropTargetLocation.AboveItem ? row.Top : row.Bottom;
            using SolidBrush mark = new(color);
            graphics.DrawLine(pen, row.Left, y, row.Right, y);
            graphics.FillPolygon(mark, new Point[] { new(row.Left, y - 6), new(row.Left + 9, y), new(row.Left, y + 6) });
            graphics.FillPolygon(mark, new Point[] { new(row.Right, y - 6), new(row.Right - 9, y), new(row.Right, y + 6) });
        }

        private void DrawDropMessage(Graphics graphics, string message)
        {
            using Font font = new("Tahoma", 10);
            Size size = TextRenderer.MeasureText(graphics, message, font) + new Size(4, 2);
            int x = Math.Max(0, Math.Min(_dropPoint.X + 5, ClientSize.Width - size.Width));
            int y = Math.Max(0, Math.Min(_dropPoint.Y + 5, ClientSize.Height - size.Height));
            Rectangle bounds = new(new Point(x, y), size);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillRoundedRectangle(Brushes.PeachPuff, bounds, new Size(8, 8));
            TextRenderer.DrawText(graphics, message, font, bounds, Color.Black,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        #endregion

        #region Drag and drop

        protected override void OnItemDrag(ItemDragEventArgs e)
        {
            base.OnItemDrag(e);
            if (!AllowRowDrag || e.Button != MouseButtons.Left)
                return;

            IReadOnlyList<object> dragged = SelectedObjects;
            if (dragged.Count == 0)
                return;

            _draggedObjects = dragged;
            try
            {
                DoDragDrop(CreateDataObject(dragged), DragDropEffects.All | DragDropEffects.Link);
            }
            finally
            {
                _draggedObjects = null;
                SetDropTarget(null, -1);
            }
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            // Only rows of this tree can be dropped. While they are dragged, OnItemDrag is still running.
            if (_draggedObjects == null)
                return;

            _dropPoint = PointToClient(new Point(e.X, e.Y));
            (int row, DropTargetLocation location) = FindDropTarget(_dropPoint);
            ModelDropEventArgs target = new(_draggedObjects, GetModelObject(row), location);
            ModelCanDrop?.Invoke(this, target);
            SetDropTarget(target, row);
            e.Effect = target.Effect;
            ScrollAtEdge();
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            SetDropTarget(null, -1);
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            ModelDropEventArgs target = _dropTarget;
            SetDropTarget(null, -1);
            if (target == null || target.Effect == DragDropEffects.None)
                return;

            // An object leaves its old place before it comes to the new one. It stays selected if the rows change only once.
            SuspendRowUpdates();
            try
            {
                ModelDropped?.Invoke(this, target);
            }
            finally
            {
                ResumeRowUpdates();
            }
        }

        private void SetDropTarget(ModelDropEventArgs target, int row)
        {
            if (target == null)
                _scrollTimer.Stop();
            // Windows asks again and again while the mouse stands still. The message moves with the mouse.
            bool isSame = target != null && _dropTarget != null && row == _dropRow
                          && target.DropTargetLocation == _dropTarget.DropTargetLocation
                          && target.EnableFeedback == _dropTarget.EnableFeedback && target.FeedbackColor == _dropTarget.FeedbackColor
                          && string.IsNullOrEmpty(target.InfoMessage) && string.IsNullOrEmpty(_dropTarget.InfoMessage);
            bool wasEmpty = target == null && _dropTarget == null;
            _dropTarget = target;
            _dropRow = row;
            if (!isSame && !wasEmpty)
                Invalidate();
        }

        /// <summary>A row, or the place between two rows when the point is near an edge of a row.</summary>
        internal (int Row, DropTargetLocation Location) FindDropTarget(Point point)
        {
            (int row, _) = CellAt(point);
            if (row >= 0)
            {
                Rectangle bounds = GetItemRect(row);
                if (point.Y + DropMargin >= bounds.Bottom)
                    return (row, DropTargetLocation.BelowItem);
                return (row, point.Y - DropMargin <= bounds.Top ? DropTargetLocation.AboveItem : DropTargetLocation.Item);
            }

            (row, _) = CellAt(new Point(point.X, point.Y + DropMargin));
            if (row >= 0)
                return (row, DropTargetLocation.AboveItem);
            (row, _) = CellAt(new Point(point.X, point.Y - DropMargin));
            return (row, row >= 0 ? DropTargetLocation.BelowItem : DropTargetLocation.None);
        }

        // Near the top and the bottom the tree scrolls, faster at the very edge.
        private void ScrollAtEdge()
        {
            int height = _rows.Count > 0 ? GetItemRect(TopItem?.Index ?? 0).Height : 0;
            int distance = Math.Min(_dropPoint.Y, ClientSize.Height - _dropPoint.Y);
            if (height == 0 || distance > height)
            {
                _scrollTimer.Stop();
                return;
            }

            _scrollDirection = _dropPoint.Y <= height ? -1 : 1;
            _scrollTimer.Interval = distance <= height / 2 ? 100 : 350;
            _scrollTimer.Start();
            ScrollIfDue(height);
        }

        private void ScrollTimer_Tick(object sender, EventArgs e)
        {
            if (_draggedObjects == null || _rows.Count == 0)
                _scrollTimer.Stop();
            else
                ScrollIfDue(GetItemRect(TopItem?.Index ?? 0).Height);
        }

        private void ScrollIfDue(int rowHeight)
        {
            long now = Environment.TickCount64;
            if (now - _lastScroll < _scrollTimer.Interval)
                return;
            _lastScroll = now;
            ListViewNative.Scroll(this, _scrollDirection * rowHeight);
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _scrollTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
