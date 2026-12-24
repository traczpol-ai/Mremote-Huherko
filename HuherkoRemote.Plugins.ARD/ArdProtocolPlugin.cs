using System.Runtime.Versioning;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins.ARD;

[SupportedOSPlatform("windows")]
public sealed class ArdProtocolPlugin : IProtocolProviderPlugin
{
    public string Id => "mRp.ARD";

    public string DisplayName => "Apple Remote Desktop";

    public Version Version { get; } = new(1, 0, 0);

    public Version MinimumHostVersion { get; } = new(1, 78, 2);

    public ProtocolType SupportedProtocol => ProtocolType.ARD;

    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
    }

    public ProtocolBase CreateProtocol()
    {
        return new ProtocolVNC();
    }
}
