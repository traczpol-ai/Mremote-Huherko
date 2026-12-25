using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Reflection;
using HuherkoRemote.UI.Forms;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>Keeps the value of every setting of the program and puts it back when disposed.</summary>
internal sealed class SettingsSnapshot : IDisposable
{
    private readonly List<(SettingsPropertyValue Setting, object Value)> _values = [];

    /// <summary>The classes with the settings of the program.</summary>
    public static IEnumerable<Type> SettingsClasses =>
        typeof(FrmMain).Assembly.GetTypes().Where(type =>
            type.Namespace == "HuherkoRemote.Properties" && type.IsSubclassOf(typeof(ApplicationSettingsBase)));

    public SettingsSnapshot()
    {
        foreach (Type type in SettingsClasses)
        {
            ApplicationSettingsBase settings = (ApplicationSettingsBase)type
                .GetProperty("Default", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            foreach (SettingsProperty property in settings.Properties)
                _values.Add((Find(settings, property.Name), settings[property.Name]));
        }
    }

    /// <summary>Changes a setting without telling the windows, also one that only the configuration file can change.</summary>
    public static void Set(ApplicationSettingsBase settings, string name, object value) => Find(settings, name).PropertyValue = value;

    public void Dispose()
    {
        foreach ((SettingsPropertyValue setting, object value) in _values)
        {
            if (!Equals(setting.PropertyValue, value))
                setting.PropertyValue = value;
        }
    }

    private static SettingsPropertyValue Find(ApplicationSettingsBase settings, string name)
    {
        _ = settings[name]; // read from the file on the first access only
        return settings.PropertyValues[name];
    }
}
