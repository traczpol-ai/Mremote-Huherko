// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>A row of a list that shows objects.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class ModelListItem : ListViewItem
    {
        public object RowObject { get; }

        /// <summary>A key of the small image list or an image.</summary>
        internal object Image { get; set; }

        internal ModelListItem(object rowObject)
        {
            RowObject = rowObject;
            UseItemStyleForSubItems = false;
        }

        public ListViewSubItem GetSubItem(int columnIndex) =>
            columnIndex >= 0 && columnIndex < SubItems.Count ? SubItems[columnIndex] : null;
    }
}
