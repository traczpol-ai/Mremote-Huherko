// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.ComponentModel;
using System.Linq;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Connection;

/// <summary>
/// Stands for a login of a connection in the Config window while every user has logins of their own: it says where the
/// login is changed instead. What would be typed here could only go to the shared list.
/// </summary>
internal sealed class LockedPropertyDescriptor(PropertyDescriptor property) : PropertyDescriptor(property.Name, AttributesOf(property))
{
    public override Type ComponentType => property.ComponentType;

    public override string Description => Language.PersonalLoginLockedDescription;

    public override bool IsReadOnly => true;

    public override Type PropertyType => typeof(string);

    public override bool CanResetValue(object component) => false;

    public override object GetValue(object component) => Language.PersonalLoginLocked;

    public override void ResetValue(object component) => throw new NotSupportedException();

    public override void SetValue(object component, object value) => throw new NotSupportedException();

    public override bool ShouldSerializeValue(object component) => false;

    // Without the attributes that hide the text of a password or give it an editor.
    private static Attribute[] AttributesOf(PropertyDescriptor property) =>
        property.Attributes.Cast<Attribute>().Where(attribute => attribute is not (PasswordPropertyTextAttribute or EditorAttribute or TypeConverterAttribute or ReadOnlyAttribute)).ToArray();
}
