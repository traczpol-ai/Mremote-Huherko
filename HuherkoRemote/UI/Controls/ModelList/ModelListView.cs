// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>
    /// A list that shows an object in every row, with sorting, groups and a menu on its header.
    /// Meant for lists of up to some hundreds of rows; every row is a real item of Windows.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class ModelListView : ModelListViewBase
    {
        private const int SortArrowWidth = 16;

        private readonly HashSet<INotifyPropertyChanged> _observedObjects = [];
        private List<object> _objects = [];
        private ModelListColumn _lastGroupColumn;
        private ImageList _rowHeightImages;
        private int _rowHeight = -1;

        /// <summary>All columns, also the hidden ones. <see cref="ListView.Columns"/> has the visible ones.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<ModelListColumn> AllColumns { get; } = [];

        /// <summary>The height of the rows in pixels, or -1 for the height that fits the font.</summary>
        [DefaultValue(-1)]
        public int RowHeight
        {
            get => _rowHeight;
            set
            {
                if (_rowHeight == value)
                    return;
                _rowHeight = value;
                // Rows are as high as the small images; there is no other way to set the height.
                ImageList previous = _rowHeightImages;
                _rowHeightImages = value > 0 ? new ImageList { ImageSize = new Size(16, Math.Min(value, 256)) } : null;
                SmallImageList = _rowHeightImages;
                previous?.Dispose();
            }
        }

        /// <summary>Whether rows follow changes of objects that report them.</summary>
        [DefaultValue(false)]
        public bool UseNotifyPropertyChanged { get; set; }

        /// <summary>Whether the menu of the header can sort and group.</summary>
        [DefaultValue(false)]
        public bool ShowCommandsInHeaderMenu { get; set; }

        /// <summary>The column that makes the groups. Without it, the sorted column does.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ModelListColumn AlwaysGroupByColumn { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ModelListColumn SortColumn { get; private set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public SortOrder SortDirection { get; private set; } = SortOrder.None;

        /// <summary>The header has the colors of Windows as long as this is empty.</summary>
        [DefaultValue(typeof(Color), "")]
        public Color HeaderBackColor { get; set; } = Color.Empty;

        [DefaultValue(typeof(Color), "")]
        public Color HeaderForeColor { get; set; } = Color.Empty;

        /// <summary>The color of the lines around the cells. There are none while it is empty.</summary>
        [DefaultValue(typeof(Color), "")]
        public Color CellBorderColor { get; set; } = Color.Empty;

        #region Rows

        [Browsable(false)]
        public IReadOnlyList<object> Objects => _objects;

        public override int GetItemCount() => Items.Count;

        public override object GetModelObject(int index) => ((ModelListItem)Items[index]).RowObject;

        public override int IndexOf(object modelObject)
        {
            if (modelObject == null)
                return -1;
            for (int i = 0; i < Items.Count; i++)
            {
                if (modelObject.Equals(GetModelObject(i)))
                    return i;
            }

            return -1;
        }

        /// <param name="preserveState">Whether the selection and the scroll position stay.</param>
        public void SetObjects(IEnumerable objects, bool preserveState = false)
        {
            if (InvokeRequired)
            {
                Invoke(() => SetObjects(objects, preserveState));
                return;
            }

            _objects = objects?.Cast<object>().ToList() ?? [];
            ObserveObjects();
            BuildList(preserveState);
        }

        public void ClearObjects() => SetObjects(null);

        public void AddObject(object modelObject)
        {
            _objects.Add(modelObject);
            ObserveObjects();
            if (ShowGroups || SortDirection != SortOrder.None)
                BuildList(true);
            else
                Items.Add(CreateItem(modelObject));
        }

        /// <summary>Makes all rows anew, in the current order and groups.</summary>
        public void BuildList(bool preserveState = true)
        {
            IReadOnlyList<object> selected = SelectedObjects;
            object focused = GetFocusedObject();
            int scrollPosition = IsHandleCreated ? ListViewNative.VerticalScrollPosition(this) : 0;
            HashSet<object> collapsed = Groups.Cast<ListViewGroup>()
                                              .Where(group => group.CollapsedState == ListViewGroupCollapsedState.Collapsed)
                                              .Select(group => group.Tag).ToHashSet();
            bool selectionHasChanged = true;

            SuspendSelectionEvents();
            BeginUpdate();
            try
            {
                Items.Clear();
                Groups.Clear();
                Items.AddRange(CreateItems(collapsed).ToArray<ListViewItem>());
                if (preserveState)
                {
                    selectionHasChanged = !RestoreSelection(selected, focused);
                }
                else
                {
                    selectionHasChanged = selected.Count > 0;
                }
            }
            finally
            {
                EndUpdate();
                ResumeSelectionEvents(selectionHasChanged);
            }

            if (preserveState)
                RestoreScrollPosition(scrollPosition);
            ShowSortArrow();
        }

        private void RestoreScrollPosition(int position)
        {
            if (position <= 0 || Items.Count == 0)
                return;
            if (Groups.Count > 0)
                ListViewNative.Scroll(this, position - ListViewNative.VerticalScrollPosition(this));
            else
                TopItem = Items[Math.Min(position, Items.Count - 1)];
        }

        public override void RefreshObjects(IEnumerable<object> modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke(() => RefreshObjects(modelObjects));
                return;
            }

            foreach (object modelObject in modelObjects)
            {
                int index = IndexOf(modelObject);
                if (index < 0)
                    continue;
                FillItem((ModelListItem)Items[index]);
                if (IsHandleCreated)
                    RedrawItems(index, index, true);
            }
        }

        private ModelListItem CreateItem(object modelObject)
        {
            ModelListItem item = new(modelObject);
            FillItem(item);
            return item;
        }

        private void ObserveObjects()
        {
            foreach (INotifyPropertyChanged observed in _observedObjects)
                observed.PropertyChanged -= Object_PropertyChanged;
            _observedObjects.Clear();
            if (!UseNotifyPropertyChanged)
                return;

            foreach (INotifyPropertyChanged observable in _objects.OfType<INotifyPropertyChanged>())
            {
                if (_observedObjects.Add(observable))
                    observable.PropertyChanged += Object_PropertyChanged;
            }
        }

        private void Object_PropertyChanged(object sender, PropertyChangedEventArgs e) => RefreshObject(sender);

        #endregion

        #region Order and groups

        public void Sort(ModelListColumn column, SortOrder direction)
        {
            if (!column.Sortable)
                return;
            SortColumn = column;
            SortDirection = direction;
            BuildList();
        }

        /// <summary>Returns to the order in which the objects were added.</summary>
        public void Unsort()
        {
            SortColumn = null;
            SortDirection = SortOrder.None;
            BuildList();
        }

        protected override void OnColumnClick(ColumnClickEventArgs e)
        {
            base.OnColumnClick(e);
            FinishCellEdit();
            ModelListColumn column = (ModelListColumn)Columns[e.Column];
            Sort(column, column == SortColumn && SortDirection == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending);
        }

        protected override ModelListColumn SearchColumn => SortColumn is { Index: >= 0 } ? SortColumn : base.SearchColumn;

        private List<ModelListItem> CreateItems(HashSet<object> collapsedGroups)
        {
            if (Columns.Count == 0 || _objects.Count == 0)
                return [];

            if (ShowGroups && SortColumn == null)
            {
                SortColumn = (ModelListColumn)Columns[0];
                SortDirection = SortOrder.Ascending;
            }

            List<object> ordered = Order(_objects);
            ModelListColumn groupColumn = ShowGroups ? FindGroupColumn() : null;
            if (groupColumn == null)
                return ordered.Select(CreateItem).ToList();

            List<ModelListItem> items = [];
            IEnumerable<(object Key, string Title, List<object> Rows)> groups = ordered
                .GroupBy(groupColumn.GetGroupKey)
                .Select(group => (group.Key, groupColumn.GetGroupTitle(group.Key), group.ToList()));
            foreach ((object key, string title, List<object> rows) in OrderGroups(groups))
            {
                ListViewGroup group = new(title)
                {
                    Tag = key,
                    CollapsedState = collapsedGroups.Contains(key) ? ListViewGroupCollapsedState.Collapsed : ListViewGroupCollapsedState.Expanded
                };
                Groups.Add(group);
                foreach (ModelListItem item in rows.Select(CreateItem))
                {
                    item.Group = group;
                    items.Add(item);
                }
            }

            return items;
        }

        // Sorting by a column that cannot make groups keeps the groups of the column before.
        private ModelListColumn FindGroupColumn()
        {
            ModelListColumn column = AlwaysGroupByColumn ?? SortColumn;
            if (column.Groupable)
                _lastGroupColumn = column;
            return _lastGroupColumn;
        }

        private List<object> Order(List<object> objects)
        {
            if (SortColumn == null || SortDirection == SortOrder.None)
                return objects;

            // Rows with the same value follow the first column.
            ModelListColumn first = SortColumn;
            ModelListColumn second = (ModelListColumn)Columns[0];
            Comparer<object> comparer = Comparer<object>.Create(CompareValues);
            return (SortDirection == SortOrder.Ascending
                ? objects.OrderBy(first.GetValue, comparer).ThenBy(second.GetValue, comparer)
                : objects.OrderByDescending(first.GetValue, comparer).ThenByDescending(second.GetValue, comparer)).ToList();
        }

        private IEnumerable<(object Key, string Title, List<object> Rows)> OrderGroups(
            IEnumerable<(object Key, string Title, List<object> Rows)> groups)
        {
            Comparer<object> comparer = Comparer<object>.Create(CompareValues);
            // Keys such as numbers have an order of their own.
            Func<(object Key, string Title, List<object> Rows), object> value = group => group.Key is IComparable ? group.Key : group.Title;
            return SortDirection == SortOrder.Descending ? groups.OrderByDescending(value, comparer) : groups.OrderBy(value, comparer);
        }

        internal static int CompareValues(object a, object b)
        {
            if (a == null || b == null)
                return (a == null ? 0 : 1) - (b == null ? 0 : 1);
            if (a is string text)
                return string.Compare(text, b.ToString(), StringComparison.CurrentCultureIgnoreCase);
            return a is IComparable comparable && a.GetType() == b.GetType() ? comparable.CompareTo(b) : 0;
        }

        #endregion

        #region Columns and header

        /// <summary>Makes every column as wide as its title needs.</summary>
        public void AutoResizeColumns()
        {
            for (int i = 0; i < Columns.Count; i++)
                AutoResizeColumn(i, ColumnHeaderAutoResizeStyle.HeaderSize);
        }

        private void FillFreeSpace()
        {
            if (Columns.Cast<ModelListColumn>().FirstOrDefault(column => column.FillsFreeSpace) is not { } filling)
                return;
            int width = ClientSize.Width - Columns.Cast<ColumnHeader>().Where(column => column != filling).Sum(column => column.Width);
            if (width > 0 && filling.Width != width)
                filling.Width = width;
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            FillFreeSpace();
        }

        private void ShowColumns()
        {
            BeginUpdate();
            try
            {
                Columns.Clear();
                Columns.AddRange(AllColumns.Where(column => column.IsVisible).ToArray<ColumnHeader>());
                BuildList();
            }
            finally
            {
                EndUpdate();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            FillFreeSpace();
            ShowSortArrow();
        }

        private void ShowSortArrow()
        {
            if (!IsHandleCreated || HeaderStyle == ColumnHeaderStyle.None)
                return;
            ListViewNative.ShowSortArrow(this, SortColumn?.Index ?? -1, SortDirection);
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            if (HeaderBackColor.IsEmpty)
            {
                e.DrawDefault = true;
                return;
            }

            using (SolidBrush background = new(HeaderBackColor))
                e.Graphics.FillRectangle(background, e.Bounds);

            Rectangle text = Rectangle.Inflate(e.Bounds, -3, 0);
            if (e.Header == SortColumn && SortDirection != SortOrder.None)
            {
                text.Width -= SortArrowWidth;
                DrawSortArrow(e.Graphics, new Rectangle(text.Right, text.Y, SortArrowWidth, text.Height));
            }

            TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, text, HeaderForeColor, CellTextFlags);
        }

        private void DrawSortArrow(Graphics graphics, Rectangle bounds)
        {
            int x = bounds.X + bounds.Width / 2;
            int y = bounds.Y + bounds.Height / 2;
            int tip = SortDirection == SortOrder.Ascending ? -3 : 3;
            graphics.FillPolygon(Brushes.SlateGray, new Point[] { new(x - 6, y - tip), new(x + 6, y - tip), new(x, y + tip) });
        }

        protected override void DrawForeground(Graphics graphics)
        {
            base.DrawForeground(graphics);
            if (CellBorderColor.IsEmpty)
                return;

            using Pen pen = new(CellBorderColor);
            for (int row = FirstVisibleRow(); row < Items.Count; row++)
            {
                Rectangle bounds = GetItemRect(row);
                if (bounds.Top > ClientSize.Height)
                    break;
                if (Items[row].Group?.CollapsedState == ListViewGroupCollapsedState.Collapsed)
                    continue;
                for (int column = 0; column < Columns.Count; column++)
                    graphics.DrawRectangle(pen, GetCellBounds(row, column));
            }
        }

        // Windows does not tell the first visible row while there are groups.
        private int FirstVisibleRow() => Groups.Count > 0 ? 0 : TopItem?.Index ?? 0;

        #endregion

        #region Menu of the header

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == ListViewNative.WM_CONTEXTMENU && m.WParam != Handle && m.WParam == ListViewNative.HeaderHandle(this))
            {
                int column = ListViewNative.HeaderColumnAt(m.WParam, PointFrom(m.LParam));
                ShowHeaderMenu(column, PointFrom(m.LParam));
                return;
            }

            base.WndProc(ref m);
        }

        private void ShowHeaderMenu(int columnIndex, Point location)
        {
            FinishCellEdit();
            ContextMenuStrip menu = CreateHeaderMenu(columnIndex);
            // The menu raises events after it has closed, so it lives until the program is idle.
            menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
            menu.Show(location);
        }

        /// <param name="columnIndex">The column that was clicked, or -1 for the empty part of the header.</param>
        internal ContextMenuStrip CreateHeaderMenu(int columnIndex)
        {
            ContextMenuStrip menu = new();
            if (ShowCommandsInHeaderMenu && columnIndex >= 0 && columnIndex < Columns.Count)
            {
                AddCommands(menu, (ModelListColumn)Columns[columnIndex]);
                if (menu.Items.Count > 0)
                    menu.Items.Add(new ToolStripSeparator());
            }

            bool columnWasClicked = false;
            foreach (ModelListColumn column in AllColumns)
            {
                ToolStripMenuItem item = new(column.Text)
                {
                    Tag = column,
                    Checked = column.IsVisible,
                    Enabled = !column.IsVisible || (column.Hideable && column.Index != 0)
                };
                item.Click += (_, _) =>
                {
                    column.IsVisible = !column.IsVisible;
                    item.Checked = column.IsVisible;
                    ShowColumns();
                };
                menu.Items.Add(item);
            }

            // Several columns can be chosen one after the other.
            menu.ItemClicked += (_, e) => columnWasClicked = e.ClickedItem?.Tag is ModelListColumn;
            menu.Closing += (_, e) =>
            {
                e.Cancel = columnWasClicked && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
                columnWasClicked = false;
            };
            return menu;
        }

        private void AddCommands(ContextMenuStrip menu, ModelListColumn column)
        {
            if (column.Sortable)
            {
                menu.Items.Add($"Sort ascending by '{column.Text}'", Properties.Resources.SortAscending_16x, (_, _) => Sort(column, SortOrder.Ascending));
                menu.Items.Add($"Sort descending by '{column.Text}'", Properties.Resources.SortDescending_16x, (_, _) => Sort(column, SortOrder.Descending));
            }

            if (column.Groupable)
            {
                menu.Items.Add($"Group by '{column.Text}'", null, (_, _) =>
                {
                    ShowGroups = true;
                    Sort(column, SortOrder.Ascending);
                });
            }

            if (ShowGroups)
            {
                if (AlwaysGroupByColumn == column)
                    menu.Items.Add($"Unlock grouping from '{column.Text}'", null, (_, _) => GroupAlwaysBy(null));
                else if (column.Groupable)
                    menu.Items.Add($"Lock grouping on '{column.Text}'", null, (_, _) => GroupAlwaysBy(column));

                menu.Items.Add("Turn off groups", null, (_, _) =>
                {
                    ShowGroups = false;
                    BuildList();
                });
            }
            else if (column.Sortable && SortDirection != SortOrder.None)
            {
                menu.Items.Add("Unsort", null, (_, _) => Unsort());
            }
        }

        private void GroupAlwaysBy(ModelListColumn column)
        {
            AlwaysGroupByColumn = column;
            BuildList();
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UseNotifyPropertyChanged = false;
                ObserveObjects();
                // Hidden columns are not disposed with the control.
                foreach (ModelListColumn column in AllColumns.Where(column => column.Index < 0))
                    column.Dispose();
            }

            base.Dispose(disposing);
            if (disposing)
                _rowHeightImages?.Dispose();
        }
    }
}
