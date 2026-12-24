// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls.FilteredPropertyGrid
{
    /// <summary>
    /// A property grid that shows a choice of the properties of an object, and whose rows can be walked through.
    /// The filters are read each time the grid builds its rows: call <see cref="Control.Refresh"/> after changing
    /// them while an object is shown.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class FilteredPropertyGrid : PropertyGrid
    {
        private FilteredObject _shown;
        private string[] _browsableProperties;
        private string[] _hiddenProperties;

        /// <summary>The object whose properties are shown.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public new object SelectedObject
        {
            get => _shown?.Target;
            set
            {
                ThrowIfAnyIsMissing(_browsableProperties, value);
                _shown = value == null ? null : new FilteredObject(this, value);
                base.SelectedObject = _shown;
            }
        }

        /// <summary>
        /// The names of the only properties to show, in this order. Null shows all of them.
        /// </summary>
        /// <exception cref="InvalidOperationException">The shown object has no property of such a name.</exception>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string[] BrowsableProperties
        {
            get => _browsableProperties;
            set
            {
                ThrowIfAnyIsMissing(value, SelectedObject);
                _browsableProperties = value;
            }
        }

        /// <summary>
        /// The names of properties that are never shown, also when <see cref="BrowsableProperties"/> names them.
        /// The shown object does not need to have them.
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string[] HiddenProperties
        {
            get => _hiddenProperties;
            set => _hiddenProperties = value;
        }

        /// <summary>The names of the properties that the filters let through.</summary>
        [Browsable(false)]
        public IEnumerable<string> VisibleProperties =>
            _shown == null ? [] : Filter(_shown.Target, [BrowsableAttribute.Yes]).Select(property => property.Name);

        /// <summary>Shows all properties of the next object again.</summary>
        protected void ClearFilters()
        {
            _browsableProperties = null;
            _hiddenProperties = null;
        }

        /// <summary>The rows of properties that are not inside a collapsed row, from top to bottom.</summary>
        public IEnumerable<GridItem> GetVisibleGridItems() => DisplayedItems().Where(IsProperty);

        /// <summary>Selects the row of the property with this name, if it is displayed.</summary>
        public void SelectGridItem(string propertyName) =>
            SelectRow(GetVisibleGridItems().FirstOrDefault(item => item.PropertyDescriptor?.Name == propertyName));

        /// <summary>Selects the next property, and after the last one the first.</summary>
        public void SelectNextGridItem() => SelectRow(FindNextGridItemProperty(SelectedGridItem));

        /// <summary>Selects the previous property, and before the first one the last.</summary>
        public void SelectPreviousGridItem() => SelectRow(FindPreviousGridItemProperty(SelectedGridItem));

        /// <summary>The property below a row, or the first one if there is none below. Null if no property is displayed.</summary>
        public GridItem FindNextGridItemProperty(GridItem startItem) => FirstPropertyAfter(startItem, DisplayedItems().ToList());

        /// <summary>The property above a row, or the last one if there is none above. Null if no property is displayed.</summary>
        public GridItem FindPreviousGridItemProperty(GridItem startItem) =>
            FirstPropertyAfter(startItem, DisplayedItems().Reverse().ToList());

        private static GridItem FirstPropertyAfter(GridItem startItem, List<GridItem> items)
        {
            int start = items.IndexOf(startItem);
            return items.Skip(start + 1).Concat(items.Take(start + 1)).FirstOrDefault(IsProperty);
        }

        private static bool IsProperty(GridItem item) => item.GridItemType == GridItemType.Property;

        private void SelectRow(GridItem item)
        {
            if (item != null)
                SelectedGridItem = item;
        }

        /// <summary>All rows in the order of display: categories, properties and the parts of expanded properties.</summary>
        private IEnumerable<GridItem> DisplayedItems()
        {
            // Without a selected row, the grid gives its invisible root here.
            GridItem root = SelectedGridItem;
            while (root?.Parent != null)
                root = root.Parent;

            return root == null ? [] : Below(root);

            static IEnumerable<GridItem> Below(GridItem parent) => parent.GridItems.Cast<GridItem>()
                .SelectMany(item => item.Expanded ? Below(item).Prepend(item) : [item]);
        }

        private IEnumerable<PropertyDescriptor> Filter(object target, Attribute[] attributes)
        {
            PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(target, attributes);
            IEnumerable<PropertyDescriptor> candidates = _browsableProperties == null
                ? properties.Cast<PropertyDescriptor>()
                : _browsableProperties.Select(name => properties[name]).Where(property => property != null);

            HashSet<string> hidden = [.. _hiddenProperties ?? []];
            return candidates.Where(property => !hidden.Contains(property.Name));
        }

        private static void ThrowIfAnyIsMissing(string[] names, object target)
        {
            if (names == null || target == null) return;

            PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(target);
            string missing = names.FirstOrDefault(name => properties[name] == null);
            if (missing != null)
                throw new InvalidOperationException($"{target.GetType().Name} has no property '{missing}'.");
        }

        /// <summary>
        /// Stands for an object towards the grid and describes it with the filtered properties only. The values are
        /// still read from and written to the object itself.
        /// </summary>
        private sealed class FilteredObject(FilteredPropertyGrid grid, object target) : CustomTypeDescriptor
        {
            public object Target => target;

            public override object GetPropertyOwner(PropertyDescriptor property) => target;

            public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

            public override PropertyDescriptorCollection GetProperties(Attribute[] attributes) =>
                new(grid.Filter(target, attributes).ToArray());

            // The grid selects this property first.
            public override PropertyDescriptor GetDefaultProperty()
            {
                PropertyDescriptor property = TypeDescriptor.GetDefaultProperty(target);
                return property == null ? null : GetProperties()[property.Name];
            }

            public override AttributeCollection GetAttributes() => TypeDescriptor.GetAttributes(target);

            public override string GetClassName() => TypeDescriptor.GetClassName(target);

            public override string GetComponentName() => TypeDescriptor.GetComponentName(target);
        }
    }
}
