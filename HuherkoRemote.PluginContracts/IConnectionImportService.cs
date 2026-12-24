using System.Collections.Generic;

namespace HuherkoRemote.PluginContracts;

public interface IConnectionImportService
{
    void ImportConnections(IEnumerable<PluginConnectionRequest> connections);
}
