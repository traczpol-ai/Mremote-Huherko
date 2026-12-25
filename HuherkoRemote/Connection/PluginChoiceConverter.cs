using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Connection;

/// <summary>
/// Shows the choices of a plugin property in a list, by their text. Nothing else can be entered, but a value that the
/// connection has already is on its list, so that it is neither lost nor hidden.
/// </summary>
internal sealed class PluginChoiceConverter(ConnectionPropertyDefinition definition) : StringConverter
{
    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
    {
        string stored = Stored(context);
        string[] values = definition.Choices.Select(choice => choice.Value).ToArray();
        return new StandardValuesCollection(Find(stored) == null ? [.. values, stored] : values);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        if (destinationType != typeof(string)) return base.ConvertTo(context, culture, value, destinationType);
        string stored = value as string ?? "";
        return Find(stored)?.Text ?? string.Format(definition.UnlistedChoiceText, stored);
    }

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (definition.Choices.FirstOrDefault(choice => choice.Text == value as string) is { } choice) return choice.Value;
        string stored = Stored(context);
        if (Find(stored) == null && ConvertTo(context, culture, stored, typeof(string)) as string == value as string) return stored;
        throw GetConvertFromException(value);
    }

    private PluginPropertyChoice? Find(string value) =>
        definition.Choices.FirstOrDefault(choice => choice.Value.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));

    private string Stored(ITypeDescriptorContext? context) => (context?.Instance as ConnectionInfo)?.GetPluginProperty(definition.Key) ?? "";
}
