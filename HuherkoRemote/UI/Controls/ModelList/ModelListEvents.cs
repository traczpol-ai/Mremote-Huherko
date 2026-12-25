// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>Decides which rows are shown.</summary>
    public interface IModelFilter
    {
        bool Filter(object modelObject);
    }

    [SupportedOSPlatform("windows")]
    public class FormatCellEventArgs(ModelListItem item, ModelListColumn column, int columnIndex) : EventArgs
    {
        public object Model => Item.RowObject;
        public ModelListItem Item { get; } = item;
        public ModelListColumn Column { get; } = column;
        public int ColumnIndex { get; } = columnIndex;
        public ListViewItem.ListViewSubItem SubItem => Item.SubItems[ColumnIndex];
    }

    [SupportedOSPlatform("windows")]
    public class CellClickEventArgs(object model, ModelListColumn column, Point location) : EventArgs
    {
        public object Model { get; } = model;
        public ModelListColumn Column { get; } = column;
        public Point Location { get; } = location;
    }

    [SupportedOSPlatform("windows")]
    public class CellToolTipEventArgs(object model, ModelListColumn column) : EventArgs
    {
        public object Model { get; } = model;
        public ModelListColumn Column { get; } = column;

        /// <summary>Nothing is shown when this stays empty.</summary>
        public string Text { get; set; }
    }

    [SupportedOSPlatform("windows")]
    public class CellEditEventArgs(ModelListItem item, ModelListColumn column, Control control) : CancelEventArgs
    {
        public object RowObject => Item.RowObject;
        public ModelListItem Item { get; } = item;
        public ModelListColumn Column { get; } = column;
        public Control Control { get; } = control;

        /// <summary>What the user entered. Only set when the edit ends.</summary>
        public object NewValue { get; internal set; }
    }

    /// <summary><see cref="Model"/> is null when all branches are meant.</summary>
    public class TreeBranchEventArgs(object model) : EventArgs
    {
        public object Model { get; } = model;
    }

    /// <summary><see cref="Model"/> is null when all branches are meant.</summary>
    public class TreeBranchCancelEventArgs(object model) : CancelEventArgs
    {
        public object Model { get; } = model;
    }

    public enum DropTargetLocation
    {
        None,
        Item,
        AboveItem,
        BelowItem
    }

    [SupportedOSPlatform("windows")]
    public class ModelDropEventArgs(IReadOnlyList<object> sourceModels, object targetModel, DropTargetLocation location) : EventArgs
    {
        public IReadOnlyList<object> SourceModels { get; } = sourceModels;
        public object TargetModel { get; } = targetModel;
        public DropTargetLocation DropTargetLocation { get; } = location;

        public DragDropEffects Effect { get; set; } = DragDropEffects.None;

        /// <summary>A reason to show beside the mouse pointer.</summary>
        public string InfoMessage { get; set; }

        /// <summary>Whether the target is marked.</summary>
        public bool EnableFeedback { get; set; } = true;

        public Color FeedbackColor { get; set; } = Color.Blue;
    }
}
