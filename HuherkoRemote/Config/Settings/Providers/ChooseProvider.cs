#if !PORTABLE
using System.Configuration;
#endif

namespace HuherkoRemote.Config.Settings.Providers
{
#if PORTABLE
    public class ChooseProvider : PortableSettingsProvider
#else
    public class ChooseProvider : LocalFileSettingsProvider
#endif
    {
    }
}