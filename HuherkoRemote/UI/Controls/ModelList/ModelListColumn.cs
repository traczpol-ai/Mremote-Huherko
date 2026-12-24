// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>
    /// A column that knows how to read its cells from the object of a row.
    /// </summary>
    [SupportedOSPlatform("windows")]
    [DesignTimeVisible(false)]
    [ToolboxItem(false)]
    public class ModelListColumn : ColumnHeader
    {
        private PropertyInfo _property;

        /// <summary>The property of the row object to show, unless there is an <see cref="AspectGetter"/>.</summary>
        [DefaultValue("")]
        public string AspectName { get; set; } = "";

        [DefaultValue(false)]
        public bool CheckBoxes { get; set; }

        [DefaultValue(true)]
        public bool IsEditable { get; set; } = true;

        /// <summary>Hidden columns are offered in the menu of the header. They are only in <see cref="ModelListView.AllColumns"/>.</summary>
        [DefaultValue(true)]
        public bool IsVisible { get; set; } = true;

        /// <summary>Whether the column takes the width that the other columns leave.</summary>
        [DefaultValue(false)]
        public bool FillsFreeSpace { get; set; }

        [DefaultValue(true)]
        public bool Hideable { get; set; } = true;

        [DefaultValue(true)]
        public bool Sortable { get; set; } = true;

        [DefaultValue(true)]
        public bool Groupable { get; set; } = true;

        [DefaultValue(false)]
        public bool UseInitialLetterForGroup { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<object, object> AspectGetter { get; set; }

        /// <summary>
        /// Returns a key of the small image list or an image. Only the first column shows images.
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<object, object> ImageGetter { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<object, object> GroupKeyGetter { get; set; }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<object, string> GroupKeyToTitleConverter { get; set; }

        public object GetValue(object rowObject)
        {
            if (rowObject == null)
                return null;
            return AspectGetter != null ? AspectGetter(rowObject) : FindProperty(rowObject)?.GetValue(rowObject);
        }

        public void PutValue(object rowObject, object value)
        {
            PropertyInfo property = FindProperty(rowObject);
            if (property is { CanWrite: true })
                property.SetValue(rowObject, value);
        }

        /// <summary>The text of a cell. A check box has none: the box shows the value.</summary>
        public string GetText(object rowObject) => CheckBoxes ? "" : GetValue(rowObject)?.ToString() ?? "";

        internal object GetGroupKey(object rowObject)
        {
            if (GroupKeyGetter != null)
                return GroupKeyGetter(rowObject);

            object value = GetValue(rowObject);
            return UseInitialLetterForGroup && value is string { Length: > 0 } text ? text[..1].ToUpper() : value;
        }

        internal string GetGroupTitle(object key) =>
            GroupKeyToTitleConverter != null ? GroupKeyToTitleConverter(key) : key?.ToString() ?? "";

        private PropertyInfo FindProperty(object rowObject)
        {
            if (string.IsNullOrEmpty(AspectName))
                return null;
            if (_property == null || _property.Name != AspectName || !_property.DeclaringType!.IsInstanceOfType(rowObject))
                _property = rowObject.GetType().GetProperty(AspectName);
            return _property;
        }
    }
}
