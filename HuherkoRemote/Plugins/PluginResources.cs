using System.Drawing;
using System.Reflection;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Plugins;

internal sealed class PluginResources : IPluginResources
{
    public Image? GetImage(string resourceName)
    {
        PropertyInfo? property = typeof(Properties.Resources).GetProperty(resourceName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        return property?.GetValue(null) as Image;
    }

    public string GetString(string resourceName, string fallback)
    {
        PropertyInfo? property = typeof(Language).GetProperty(resourceName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        return property?.GetValue(null) as string ?? fallback;
    }
}
