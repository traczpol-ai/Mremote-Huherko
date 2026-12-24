using System.Collections.Generic;

namespace HuherkoRemote.PluginContracts;

public interface IConnectionPropertyProviderPlugin : IPlugin
{
    IReadOnlyCollection<ConnectionPropertyDefinition> ConnectionProperties { get; }
}
