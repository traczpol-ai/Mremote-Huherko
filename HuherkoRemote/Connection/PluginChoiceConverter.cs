using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Connection;

/// <summary>Shows the choices of a plugin property in a list, by their text, and accepts any other value that is typed.</summary>
internal sealed class PluginChoiceConverter(IReadOnlyList<PluginPropertyChoice> choices) : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) =>
        new(choices.Select(choice => choice.Value).ToArray());

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType == typeof(string) && choices.FirstOrDefault(choice => choice.Value == (value as string ?? "")) is { } known)
            return known.Text;
        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is not string text) return base.ConvertFrom(context, culture, value);
        return choices.FirstOrDefault(choice => choice.Text == text)?.Value ?? text.Trim();
    }
}
