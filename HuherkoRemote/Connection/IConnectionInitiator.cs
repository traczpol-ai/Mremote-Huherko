using System.Collections.Generic;
using HuherkoRemote.Container;
using HuherkoRemote.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Connection
{
    public interface IConnectionInitiator
    {
        IEnumerable<string> ActiveConnections { get; }

        void OpenConnection(
            ContainerInfo containerInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow? conForm = null,
            DockPane? targetPane = null,
            int? targetContentIndex = null);

        void OpenConnection(
            ConnectionInfo connectionInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow? conForm = null,
            DockPane? targetPane = null,
            int? targetContentIndex = null,
            DockContent? targetPanePlaceholder = null);

        bool SwitchToOpenConnection(ConnectionInfo connectionInfo);
    }
}