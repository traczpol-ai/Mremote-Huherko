using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.UI.Controls.ConnectionTree;
using HuherkoRemote.UI.Panels;

namespace HuherkoRemote.Tree
{
    /// <summary>
    /// Opens the connections of the previous session again, each in the panel it was in. They follow one after another:
    /// together, several windows would ask for logins at the same time, and the connections behind them would run out of time.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class PreviousSessionOpener : IConnectionTreeDelegate
    {
        private readonly IConnectionInitiator _connectionInitiator;
        private readonly Func<SessionPanels> _loadPanels;
        private readonly Func<Task<bool>> _whenReady;

        private Task _lastRun = Task.CompletedTask;
        private int _run;

        /// <param name="loadPanels">Reads where the connections were. Null opens them in the usual panels.</param>
        /// <param name="whenReady">See <see cref="ReopenRequest.WhenReady"/></param>
        public PreviousSessionOpener(IConnectionInitiator connectionInitiator, Func<SessionPanels> loadPanels = null, Func<Task<bool>> whenReady = null)
        {
            _connectionInitiator = connectionInitiator ?? throw new ArgumentNullException(nameof(connectionInitiator));
            _loadPanels = loadPanels ?? (() => SessionPanels.Empty);
            _whenReady = whenReady ?? (() => Task.FromResult(true));
        }

        public void Execute(IConnectionTree connectionTree) => _ = ReopenAsync(connectionTree);

        /// <summary>Completes after the last connection.</summary>
        internal Task ReopenAsync(IConnectionTree connectionTree)
        {
            ContainerInfo root = connectionTree.GetRootConnectionNode();
            List<ConnectionInfo> connections = root.GetRecursiveChildList()
                .Where(node => node is not ContainerInfo && node.PleaseConnect && !IsActive(node))
                .ToList();
            foreach (ConnectionInfo connection in connections)
                connection.IsWaitingToReopen = true;

            // A list that is loaded again replaces the connections that still wait.
            _run++;
            return _lastRun = ReopenAsync(_lastRun, root, connections, _run);
        }

        private async Task ReopenAsync(Task before, ContainerInfo root, List<ConnectionInfo> connections, int run)
        {
            // The list is still being loaded at this moment, and the windows at the start come before the connections.
            await Task.Yield();
            await before;
            if (connections.Count == 0) return;

            SessionPanels panels = _loadPanels();
            bool mayAsk = true;
            int left = 0;
            foreach (ConnectionInfo connection in connections)
            {
                // What still waits when the program closes is opened the next time.
                if (!await _whenReady() || run != _run) return;

                try
                {
                    // Meanwhile the user can have opened or deleted it.
                    if (IsActive(connection) || connection.GetRootParent() != root) continue;

                    string panel = panels.PanelOf(connection.ConstantID);
                    ReopenResult result = await _connectionInitiator.ReopenConnectionAsync(connection,
                        new ReopenRequest(panel, panels.PlacementOf(panel), mayAsk, _whenReady));
                    // Cancelling one question is enough to be left alone. What needs no answer still opens.
                    if (result == ReopenResult.Cancelled) mayAsk = false;
                    if (result == ReopenResult.NeedsAnswer) left++;
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnectionOpenFailed, ex);
                }
                finally
                {
                    connection.IsWaitingToReopen = false;
                }
            }

            if (left > 0)
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.PreviousSessionNotAsked, left));
        }

        private bool IsActive(ConnectionInfo connection) => _connectionInitiator.ActiveConnections.Contains(connection.ConstantID);
    }
}
