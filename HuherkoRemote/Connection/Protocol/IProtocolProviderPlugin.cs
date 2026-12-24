using System.Runtime.Versioning;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Connection.Protocol;

[SupportedOSPlatform("windows")]
public interface IProtocolProviderPlugin : IPlugin
{
    ProtocolType SupportedProtocol { get; }

    ProtocolBase CreateProtocol();
}
