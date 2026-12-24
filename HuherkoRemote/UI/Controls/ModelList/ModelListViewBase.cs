// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using HuherkoRemote.App;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>
    /// What the lists and trees of the application have in common: a list view in which every row shows
    /// an object. It draws the cells, selects by object, edits cells in place, finds rows by typing and
    /// copies the selected rows.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public abstract class ModelListViewBase : ListView
    {
        protected const TextFormatFlags CellTextFlags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                                                        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                                                        TextFormatFlags.PreserveGraphicsTranslateTransform;

        private const int TypingPauseMilliseconds = 1000;
        private const int MinimumEditorWidth = 50;

        private const int ToolTipDuration = 5000;

        private readonly ToolTip _toolTip = new();
        private readonly Timer _toolTipTimer = new();
        private bool _toolTipIsShown;
        private (int Row, int Column) _toolTipCell = (-1, -1);

        private readonly List<Rectangle> _drawnCells = [];

        private int _suspendedSelectionEvents;
        private bool _selectionChangedIsPending;

        private string _typedText = "";
        private long _lastTyped;

        private Control _editor;
        private CellEditEventArgs _edit;
        private bool _editIsEnding;

        protected ModelListViewBase()
        {
            View = View.Details;
            OwnerDraw = true;
            // Without it, rows flicker when the mouse moves over them.
            DoubleBuffered = true;
            _toolTipTimer.Tick += ToolTipTimer_Tick;
        }

        #region Appearance and behavior

        [DefaultValue(typeof(Color), "Highlight")]
        public Color SelectedBackColor { get; set; } = SystemColors.Highlight;

        [DefaultValue(typeof(Color), "HighlightText")]
        public Color SelectedForeColor { get; set; } = SystemColors.HighlightText;

        /// <summary>The selection while the focus is somewhere else.</summary>
        [DefaultValue(typeof(Color), "Control")]
        public Color UnfocusedSelectedBackColor { get; set; } = SystemColors.Control;

        [DefaultValue(typeof(Color), "ControlText")]
        public Color UnfocusedSelectedForeColor { get; set; } = SystemColors.ControlText;

        [DefaultValue(true)]
        public bool CopySelectionOnControlC { get; set; } = true;

        [DefaultValue(true)]
        public bool SelectAllOnControlA { get; set; } = true;

        /// <summary>Whether F2 edits the focused row and a click changes a check box.</summary>
        [DefaultValue(false)]
        public bool CellEditing { get; set; }

        /// <summary>Raised once after the user or the program has finished changing the selection.</summary>
        public event EventHandler SelectionChanged;

        public event EventHandler<FormatCellEventArgs> FormatCell;
        public event EventHandler<CellClickEventArgs> CellClick;
        public event EventHandler<CellToolTipEventArgs> CellToolTipShowing;
        public event EventHandler<CellEditEventArgs> CellEditStarting;

        /// <summary>
        /// Raised when the editor closes. <see cref="CancelEventArgs.Cancel"/> is set when the user
        /// cancelled; a handler can set it to keep the value from being written to the object.
        /// </summary>
        public event EventHandler<CellEditEventArgs> CellEditFinishing;

        #endregion

        #region Rows

        public abstract int GetItemCount();

        public abstract object GetModelObject(int index);

        /// <returns>The row that shows the object, or -1.</returns>
        public abstract int IndexOf(object modelObject);

        /// <summary>Shows the current values of the object. Can be called from every thread.</summary>
        public void RefreshObject(object modelObject) => RefreshObjects([modelObject]);

        /// <inheritdoc cref="RefreshObject"/>
        public abstract void RefreshObjects(IEnumerable<object> modelObjects);

        public ModelListItem ModelToItem(object modelObject)
        {
            int index = IndexOf(modelObject);
            return index < 0 ? null : (ModelListItem)Items[index];
        }

        /// <returns>The object in the row at the point, or null.</returns>
        public object GetModelObjectAt(int x, int y)
        {
            (int row, _) = CellAt(new Point(x, y));
            return row < 0 ? null : GetModelObject(row);
        }

        public void EnsureModelVisible(object modelObject)
        {
            int index = IndexOf(modelObject);
            if (index >= 0)
                EnsureVisible(index);
        }

        /// <summary>Gives the item the current texts, image and colors of its object.</summary>
        protected void FillItem(ModelListItem item)
        {
            for (int i = 0; i < Columns.Count; i++)
            {
                ModelListColumn column = (ModelListColumn)Columns[i];
                string text = column.GetText(item.RowObject);
                if (i >= item.SubItems.Count)
                    item.SubItems.Add(text);
                else if (item.SubItems[i].Text != text)
                    item.SubItems[i].Text = text;

                item.SubItems[i].ResetStyle();
                if (i == 0)
                    item.Image = column.ImageGetter?.Invoke(item.RowObject);
            }

            if (FormatCell == null)
                return;
            for (int i = 0; i < Columns.Count; i++)
                FormatCell(this, new FormatCellEventArgs(item, (ModelListColumn)Columns[i], i));
        }

        #endregion

        #region Selection

        /// <summary>The object of the selected row, or null if not exactly one row is selected.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public object SelectedObject
        {
            get => SelectedIndex is int index and >= 0 ? GetModelObject(index) : null;
            set
            {
                if (value != null && IndexOf(value) >= 0)
                    SelectObject(value, true);
                else
                    SelectedIndex = -1;
            }
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IReadOnlyList<object> SelectedObjects =>
            SelectedIndices.Cast<int>().Where(index => index < GetItemCount()).Select(GetModelObject).ToList();

        /// <summary>The selected row, or -1 if not exactly one row is selected.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int SelectedIndex
        {
            get
            {
                SelectedIndexCollection selected = SelectedIndices;
                return selected.Count == 1 && selected[0] is int index && index < GetItemCount() ? index : -1;
            }
            set
            {
                CreateHandleForSelection();
                if (SelectedIndices.Count > 0)
                    SelectedIndices.Clear();
                if (value >= 0 && value < GetItemCount())
                    SelectedIndices.Add(value);
            }
        }

        [Browsable(false)]
        public ModelListItem SelectedItem => SelectedIndex is int index and >= 0 ? (ModelListItem)Items[index] : null;

        /// <summary>Selects only the row of the object.</summary>
        public void SelectObject(object modelObject, bool setFocus = false)
        {
            int index = IndexOf(modelObject);
            if (index < 0)
                return;

            if (SelectedIndex != index)
                SelectedIndex = index;
            if (setFocus)
                Items[index].Focused = true;
        }

        public void SelectAll()
        {
            if (!MultiSelect || GetItemCount() == 0)
                return;

            CreateHandleForSelection();
            SuspendSelectionEvents();
            try
            {
                for (int i = 0; i < GetItemCount(); i++)
                    SelectedIndices.Add(i);
            }
            finally
            {
                ResumeSelectionEvents(true);
            }
        }

        /// <summary>Selects the rows of the objects that are still shown, without raising events.</summary>
        /// <returns>Whether all of them are still shown.</returns>
        protected bool RestoreSelection(IReadOnlyList<object> selected, object focused)
        {
            bool complete = true;
            foreach (object modelObject in selected)
            {
                int index = IndexOf(modelObject);
                if (index >= 0)
                    SelectedIndices.Add(index);
                else
                    complete = false;
            }

            int focusedIndex = IndexOf(focused);
            if (focusedIndex >= 0)
                Items[focusedIndex].Focused = true;
            return complete;
        }

        protected object GetFocusedObject() => (FocusedItem as ModelListItem)?.RowObject;

        protected void SuspendSelectionEvents() => _suspendedSelectionEvents++;

        protected void ResumeSelectionEvents(bool selectionHasChanged)
        {
            _suspendedSelectionEvents--;
            if (selectionHasChanged)
                OnSelectedIndexChanged(EventArgs.Empty);
        }

        // Windows keeps the selection of a virtual list, so there is none before the window exists.
        private void CreateHandleForSelection()
        {
            if (VirtualMode && !IsHandleCreated)
                CreateHandle();
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            if (_suspendedSelectionEvents > 0)
                return;

            base.OnSelectedIndexChanged(e);
            ScheduleSelectionChanged();
        }

        protected override void OnVirtualItemsSelectionRangeChanged(ListViewVirtualItemsSelectionRangeChangedEventArgs e)
        {
            base.OnVirtualItemsSelectionRangeChanged(e);
            if (_suspendedSelectionEvents == 0)
                ScheduleSelectionChanged();
        }

        // A click with Shift changes many rows, and every change raises an event. The program is idle after the last one.
        private void ScheduleSelectionChanged()
        {
            if (_selectionChangedIsPending)
                return;
            _selectionChangedIsPending = true;
            Application.Idle += RaiseSelectionChanged;
        }

        private void RaiseSelectionChanged(object sender, EventArgs e)
        {
            Application.Idle -= RaiseSelectionChanged;
            _selectionChangedIsPending = false;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        // The selection has another color without the focus, and Windows redraws only a part of it.
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        #endregion

        #region Cells

        /// <summary>The place of a cell in the client area. The first cell includes the indentation.</summary>
        protected Rectangle GetCellBounds(int row, int column)
        {
            if (column > 0)
                return Items[row].SubItems[column].Bounds;

            Rectangle bounds = GetItemRect(row, ItemBoundsPortion.Entire);
            bounds.Width = Columns[0].Width;
            return bounds;
        }

        /// <returns>The row and the column at the point, or -1 for both.</returns>
        protected (int Row, int Column) CellAt(Point point)
        {
            int row = RowAt(point);
            if (row < 0)
                return (-1, -1);

            for (int i = 0; i < Columns.Count; i++)
            {
                if (GetCellBounds(row, i).Contains(point))
                    return (row, i);
            }

            return (-1, -1);
        }

        private int RowAt(Point point)
        {
            if (GetItemCount() == 0 || !IsHandleCreated)
                return -1;
            if (FullRowSelect)
                return HitTest(point).Item?.Index ?? -1;

            // Windows does not find a row beside its text here. All rows have the same height.
            int top = TopItem?.Index ?? 0;
            Rectangle bounds = GetItemRect(top);
            if (point.Y < bounds.Top || bounds.Height <= 0)
                return -1;
            int row = top + (point.Y - bounds.Top) / bounds.Height;
            return row < GetItemCount() ? row : -1;
        }

        /// <summary>The part of a cell that is left for the image and the text.</summary>
        protected virtual Rectangle GetContentBounds(int row, int column, Rectangle cellBounds)
        {
            int margin = column == 0 ? 4 : 1;
            cellBounds.X += margin;
            cellBounds.Width -= margin;
            return cellBounds;
        }

        /// <summary>An image that is missing in the list leaves its place empty, so that the names stay in line.</summary>
        protected Size GetImageSize(object image)
        {
            if (image is Image picture)
                return picture.Size;
            return image is string { Length: > 0 } && SmallImageList != null ? SmallImageList.ImageSize : Size.Empty;
        }

        private int ImageIndexOf(object image) => image is string key ? SmallImageList.Images.IndexOfKey(key) : -1;

        private static Rectangle GetCheckBoxBounds(Graphics graphics, Rectangle content)
        {
            Size size = CheckBoxRenderer.GetGlyphSize(graphics, CheckBoxState.UncheckedNormal);
            return new Rectangle(new Point(content.X, content.Y + (content.Height - size.Height) / 2), size);
        }

        #endregion

        #region Drawing

        // Everything is drawn in OnDrawSubItem. Windows draws the first cell alone when the mouse moves over
        // a row, and a background drawn here would then erase the other cells.
        protected override void OnDrawItem(DrawListViewItemEventArgs e) => e.DrawDefault = false;

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            e.DrawDefault = false;
            Rectangle bounds = e.Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0 || e.Item is not ModelListItem item)
                return;

            using BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, bounds);
            bool selected = item.Selected;
            using (SolidBrush background = new(GetCellBackColor(e.SubItem, selected)))
                buffer.Graphics.FillRectangle(background, bounds);
            DrawCell(buffer.Graphics, item, e.ItemIndex, e.ColumnIndex, bounds, selected);
            buffer.Render();
            _drawnCells.Add(bounds);
        }

        private Color GetCellBackColor(ListViewItem.ListViewSubItem subItem, bool selected)
        {
            if (!Enabled)
                return SystemColors.Control;
            return selected && FullRowSelect && ShowsSelection ? CurrentSelectedBackColor : subItem.BackColor;
        }

        private bool ShowsSelection => Focused || !HideSelection;
        private Color CurrentSelectedBackColor => Focused ? SelectedBackColor : UnfocusedSelectedBackColor;
        private Color CurrentSelectedForeColor => Focused ? SelectedForeColor : UnfocusedSelectedForeColor;

        /// <summary>Draws a cell over its background.</summary>
        protected virtual void DrawCell(Graphics graphics, ModelListItem item, int row, int column, Rectangle bounds, bool selected)
        {
            Rectangle content = GetContentBounds(row, column, bounds);
            if (((ModelListColumn)Columns[column]).CheckBoxes)
            {
                CheckBoxRenderer.DrawCheckBox(graphics, GetCheckBoxBounds(graphics, content).Location,
                    GetCheckBoxState((ModelListColumn)Columns[column], item.RowObject));
                return;
            }

            if (column == 0)
            {
                int imageWidth = DrawImage(graphics, item.Image, content, bounds.Location, selected);
                content.X += imageWidth;
                content.Width -= imageWidth;
            }

            bool highlighted = selected && ShowsSelection && (column == 0 || FullRowSelect);
            Color foreColor = highlighted ? CurrentSelectedForeColor : item.SubItems[column].ForeColor;
            // Without FullRowSelect, only the text of the first column shows the selection.
            Color backColor = highlighted && !FullRowSelect ? CurrentSelectedBackColor : Color.Transparent;
            TextRenderer.DrawText(graphics, item.SubItems[column].Text, Font, content, foreColor, backColor, CellTextFlags);
        }

        private CheckBoxState GetCheckBoxState(ModelListColumn column, object rowObject)
        {
            bool isChecked = column.GetValue(rowObject) is true;
            if (!CellEditing || !column.IsEditable)
                return isChecked ? CheckBoxState.CheckedDisabled : CheckBoxState.UncheckedDisabled;
            return isChecked ? CheckBoxState.CheckedNormal : CheckBoxState.UncheckedNormal;
        }

        private int DrawImage(Graphics graphics, object image, Rectangle content, Point origin, bool selected)
        {
            Size size = GetImageSize(image);
            if (size.IsEmpty)
                return 0;

            Point location = new(content.X, content.Y + Math.Max(0, (content.Height - size.Height) / 2));
            if (image is Image picture)
                graphics.DrawImage(picture, new Rectangle(location, size));
            else if (ImageIndexOf(image) is int index and >= 0)
                ListViewNative.DrawImage(graphics, SmallImageList, index,
                    new Point(location.X - origin.X, location.Y - origin.Y), selected);
            return size.Width;
        }

        /// <summary>Draws over the finished rows.</summary>
        /// <param name="drawnCells">The places of the cells that were drawn this time.</param>
        protected virtual void DrawForeground(Graphics graphics, IReadOnlyList<Rectangle> drawnCells)
        {
        }

        private void HandleCustomDraw(ref Message m)
        {
            ListViewNative.NMCUSTOMDRAW info = Marshal.PtrToStructure<ListViewNative.NMCUSTOMDRAW>(m.LParam);
            if (info.dwDrawStage == ListViewNative.CDDS_POSTPAINT)
            {
                using Graphics graphics = Graphics.FromHdc(info.hdc);
                DrawForeground(graphics, _drawnCells);
                return;
            }

            if (info.dwDrawStage == ListViewNative.CDDS_PREPAINT)
                _drawnCells.Clear();
            base.WndProc(ref m);
            if (info.dwDrawStage == ListViewNative.CDDS_PREPAINT)
                m.Result = (IntPtr)((long)m.Result | ListViewNative.CDRF_NOTIFYPOSTPAINT);
        }

        #endregion

        #region Mouse

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case ListViewNative.WM_REFLECT_NOTIFY
                    when Marshal.PtrToStructure<ListViewNative.NMHDR>(m.LParam).code == ListViewNative.NM_CUSTOMDRAW:
                    HandleCustomDraw(ref m);
                    return;

                case ListViewNative.WM_LBUTTONDOWN:
                case ListViewNative.WM_LBUTTONDBLCLK:
                    FinishCellEdit();
                    // The list must not see the click, because it would change the selection.
                    if (HandleLeftClick(PointFrom(m.LParam)))
                        return;
                    break;

                case ListViewNative.WM_RBUTTONDOWN:
                case ListViewNative.WM_HSCROLL:
                case ListViewNative.WM_VSCROLL:
                case ListViewNative.WM_MOUSEWHEEL:
                    FinishCellEdit();
                    break;
            }

            base.WndProc(ref m);
        }

        protected static Point PointFrom(IntPtr lParam) => new((short)(long)lParam, (short)((long)lParam >> 16));

        /// <returns>Whether the click was meant for something inside of the cell.</returns>
        protected virtual bool HandleLeftClick(Point point)
        {
            (int row, int columnIndex) = CellAt(point);
            if (row < 0 || Columns[columnIndex] is not ModelListColumn { CheckBoxes: true } column)
                return false;

            using (Graphics graphics = CreateGraphics())
            {
                if (!GetCheckBoxBounds(graphics, GetContentBounds(row, columnIndex, GetCellBounds(row, columnIndex))).Contains(point))
                    return false;
            }

            if (CellEditing && column.IsEditable)
            {
                object rowObject = GetModelObject(row);
                column.PutValue(rowObject, column.GetValue(rowObject) is not true);
                RefreshObject(rowObject);
            }

            return true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right || CellClick == null || IsDisposed)
                return;

            (int row, int column) = CellAt(e.Location);
            if (row >= 0)
                CellClick(this, new CellClickEventArgs(GetModelObject(row), (ModelListColumn)Columns[column], e.Location));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            UpdateToolTip(CellAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            UpdateToolTip((-1, -1));
        }

        private void UpdateToolTip((int Row, int Column) cell)
        {
            if (CellToolTipShowing == null || cell == _toolTipCell)
                return;

            // From one cell to the next, the tooltip follows sooner.
            _toolTipTimer.Interval = _toolTipIsShown ? SystemInformation.DoubleClickTime / 5 : SystemInformation.DoubleClickTime;
            HideToolTip();
            _toolTipCell = cell;
            string text = GetToolTipOfCell();
            if (!string.IsNullOrEmpty(text))
                _toolTipTimer.Start();
            ListViewNative.ActivateOwnToolTip(this, string.IsNullOrEmpty(text));
        }

        private string GetToolTipOfCell() =>
            _toolTipCell.Row >= 0 && _toolTipCell.Row < GetItemCount() && _toolTipCell.Column < Columns.Count
                ? GetCellToolTip(GetModelObject(_toolTipCell.Row), (ModelListColumn)Columns[_toolTipCell.Column])
                : null;

        private void ToolTipTimer_Tick(object sender, EventArgs e)
        {
            _toolTipTimer.Stop();
            string text = GetToolTipOfCell();
            Point mouse = PointToClient(MousePosition);
            // The list can have scrolled, or another window can lie over it.
            if (string.IsNullOrEmpty(text) || CellAt(mouse) != _toolTipCell || IsCellEditing)
                return;
            _toolTip.Show(text, this, mouse.X, mouse.Y + 20, ToolTipDuration);
            _toolTipIsShown = true;
        }

        private void HideToolTip()
        {
            _toolTipTimer.Stop();
            if (_toolTipIsShown)
                _toolTip.Hide(this);
            _toolTipIsShown = false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            HideToolTip();
            base.OnMouseDown(e);
        }

        internal string GetCellToolTip(object modelObject, ModelListColumn column)
        {
            CellToolTipEventArgs args = new(modelObject, column);
            CellToolTipShowing?.Invoke(this, args);
            return args.Text;
        }

        #endregion

        #region Keyboard

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (IsCellEditing)
                return HandleEditorKey(keyData);

            switch (keyData)
            {
                case Keys.F2 when CellEditing && FocusedItem is ModelListItem focused && ((ModelListColumn)Columns[0]).IsEditable:
                    StartCellEdit(focused, 0);
                    return true;
                case Keys.Control | Keys.C when CopySelectionOnControlC:
                    CopySelectionToClipboard();
                    return true;
                case Keys.Control | Keys.A when SelectAllOnControlA:
                    SelectAll();
                    return true;
                default:
                    return base.ProcessDialogKey(keyData);
            }
        }

        /// <summary>The column in which typing finds a row.</summary>
        protected virtual ModelListColumn SearchColumn => Columns.Count > 0 ? (ModelListColumn)Columns[0] : null;

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.Handled)
                return;

            // The search of Windows knows only the first column.
            e.Handled = true;
            if (e.KeyChar == (char)Keys.Back)
                _typedText = "";
            else if (!char.IsControl(e.KeyChar))
                FindByTyping(e.KeyChar);
        }

        private void FindByTyping(char character)
        {
            long now = Environment.TickCount64;
            _typedText = now - _lastTyped < TypingPauseMilliseconds ? _typedText + character : character.ToString();
            _lastTyped = now;

            // A single character leads to the next match, further ones can still match the same row.
            int start = FocusedItem?.Index ?? 0;
            if (_typedText.Length == 1 && FocusedItem != null)
                start++;

            int found = FindRow(_typedText, start);
            if (found < 0)
            {
                System.Media.SystemSounds.Beep.Play();
                return;
            }

            SelectedIndex = found;
            Items[found].Focused = true;
            EnsureVisible(found);
        }

        /// <returns>The first row from <paramref name="start"/> on, and then from the top, whose text begins like this, or -1.</returns>
        internal int FindRow(string text, int start)
        {
            ModelListColumn column = SearchColumn;
            int count = GetItemCount();
            for (int i = 0; column != null && i < count; i++)
            {
                int row = (start + i) % count;
                if (column.GetText(GetModelObject(row)).StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                    return row;
            }

            return -1;
        }

        #endregion

        #region Copying

        private void CopySelectionToClipboard()
        {
            IReadOnlyList<object> selected = SelectedObjects;
            if (selected.Count == 0)
                return;

            try
            {
                Clipboard.SetDataObject(CreateDataObject(selected), true);
            }
            catch (ExternalException ex)
            {
                // Another program holds the clipboard.
                Runtime.MessageCollector.AddExceptionMessage("Copying the selected rows failed.", ex);
            }
        }

        /// <summary>The rows as text, as CSV and as a table for word processors.</summary>
        protected DataObject CreateDataObject(IEnumerable<object> modelObjects)
        {
            List<string[]> rows = modelObjects
                                  .Select(row => Columns.Cast<ModelListColumn>().Select(column => ModelListExport.CellText(column, row)).ToArray())
                                  .ToList();
            DataObject data = new();
            data.SetText(ModelListExport.ToText(rows), TextDataFormat.UnicodeText);
            data.SetText(ModelListExport.ToCsv(rows), TextDataFormat.CommaSeparatedValue);
            data.SetText(ModelListExport.ToClipboardHtml(rows), TextDataFormat.Html);
            return data;
        }

        #endregion

        #region Editing

        [Browsable(false)]
        public bool IsCellEditing => _editor != null;

        /// <summary>Opens an editor over the cell, unless a handler of <see cref="CellEditStarting"/> refuses.</summary>
        public void StartCellEdit(ModelListItem item, int columnIndex)
        {
            if (item == null || columnIndex < 0 || columnIndex >= Columns.Count)
                return;
            FinishCellEdit();

            ModelListColumn column = (ModelListColumn)Columns[columnIndex];
            Control editor = column.CheckBoxes
                ? new CheckBox { Checked = column.GetValue(item.RowObject) is true, BackColor = BackColor }
                : new TextBox { Text = column.GetText(item.RowObject) };
            editor.Font = Font;
            editor.Bounds = GetEditorBounds(item, columnIndex, editor.PreferredSize.Height);

            CellEditEventArgs edit = new(item, column, editor);
            CellEditStarting?.Invoke(this, edit);
            if (edit.Cancel)
            {
                editor.Dispose();
                return;
            }

            _edit = edit;
            _editor = editor;
            Controls.Add(editor);
            editor.Focus();
            (editor as TextBox)?.SelectAll();
            editor.Leave += Editor_Leave;
        }

        protected virtual Rectangle GetEditorBounds(ModelListItem item, int columnIndex, int height)
        {
            Rectangle content = GetContentBounds(item.Index, columnIndex, GetCellBounds(item.Index, columnIndex));
            int imageWidth = columnIndex == 0 ? GetImageSize(item.Image).Width : 0;
            int margin = columnIndex == 0 ? 0 : 2;
            return new Rectangle(content.X + imageWidth + margin, content.Y + (content.Height - height) / 2,
                Math.Max(MinimumEditorWidth, content.Width - imageWidth - margin), height);
        }

        private void Editor_Leave(object sender, EventArgs e) => FinishCellEdit();

        /// <summary>Closes the editor and writes the new value to the object.</summary>
        public void FinishCellEdit() => EndCellEdit(false);

        /// <summary>Closes the editor and forgets what was entered.</summary>
        public void CancelCellEdit() => EndCellEdit(true);

        private void EndCellEdit(bool cancel)
        {
            // Handlers and the removal of the editor can move the focus, which ends the edit too.
            if (_editor == null || _editIsEnding)
                return;

            _editIsEnding = true;
            CellEditEventArgs edit = _edit;
            try
            {
                edit.NewValue = edit.Control is CheckBox checkBox ? checkBox.Checked : edit.Control.Text;
                edit.Cancel = cancel;
                CellEditFinishing?.Invoke(this, edit);
                if (!edit.Cancel)
                {
                    edit.Column.PutValue(edit.RowObject, edit.NewValue);
                    RefreshObject(edit.RowObject);
                }
            }
            finally
            {
                bool hadFocus = edit.Control.ContainsFocus;
                edit.Control.Leave -= Editor_Leave;
                _editor = null;
                _edit = null;
                Controls.Remove(edit.Control);
                edit.Control.Dispose();
                if (hadFocus)
                    Focus();
                Invalidate();
                _editIsEnding = false;
            }
        }

        private bool HandleEditorKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    CancelCellEdit();
                    return true;
                case Keys.Enter:
                    FinishCellEdit();
                    return true;
                case Keys.Tab:
                case Keys.Alt | Keys.Right:
                    EditNeighbor(0, 1);
                    return true;
                case Keys.Shift | Keys.Tab:
                case Keys.Alt | Keys.Left:
                    EditNeighbor(0, -1);
                    return true;
                case Keys.Alt | Keys.Down:
                    EditNeighbor(1, 0);
                    return true;
                case Keys.Alt | Keys.Up:
                    EditNeighbor(-1, 0);
                    return true;
                default:
                    return false;
            }
        }

        // Within a row, the columns go round. Beyond the first and the last row, the next column follows.
        private void EditNeighbor(int rowStep, int columnStep)
        {
            object rowObject = _edit.RowObject;
            List<int> editable = Enumerable.Range(0, Columns.Count).Where(i => ((ModelListColumn)Columns[i]).IsEditable).ToList();
            int position = editable.IndexOf(_edit.Column.Index);
            FinishCellEdit();

            int row = IndexOf(rowObject);
            // An edit that was started by the program follows rules of its own.
            if (row < 0 || position < 0 || !CellEditing)
                return;

            row += rowStep;
            if (row < 0 || row >= GetItemCount())
            {
                columnStep = rowStep;
                row = row < 0 ? GetItemCount() - 1 : 0;
            }

            position = (position + columnStep + editable.Count) % editable.Count;
            EnsureVisible(row);
            StartCellEdit((ModelListItem)Items[row], editable[position]);
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Application.Idle -= RaiseSelectionChanged;
                _toolTipTimer.Dispose();
                _toolTip.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
