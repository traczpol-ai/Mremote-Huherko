using System.Collections.Generic;
using System.Threading.Tasks;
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

        /// <summary>Opens a connection of the previous session again, and waits until it is connected or has failed.</summary>
        Task<ReopenResult> ReopenConnectionAsync(ConnectionInfo connectionInfo, ReopenRequest request);

        bool SwitchToOpenConnection(ConnectionInfo connectionInfo);
    }
}