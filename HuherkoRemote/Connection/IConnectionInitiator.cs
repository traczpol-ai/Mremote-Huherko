using System.Collections.Generic;
using HuherkoRemote.Container;
using HuherkoRemote.Credential.Personal;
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

        /// <param name="logins">The logins of the session that is opened again, or null</param>
        void OpenConnection(
            ConnectionInfo connectionInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow? conForm = null,
            DockPane? targetPane = null,
            int? targetContentIndex = null,
            DockContent? targetPanePlaceholder = null,
            SessionLogins? logins = null);

        bool SwitchToOpenConnection(ConnectionInfo connectionInfo);
    }
}