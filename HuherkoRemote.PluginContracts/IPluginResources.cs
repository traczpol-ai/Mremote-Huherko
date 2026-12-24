using System.Drawing;

namespace HuherkoRemote.PluginContracts;

public interface IPluginResources
{
    Image? GetImage(string resourceName);

    string GetString(string resourceName, string fallback);
}
