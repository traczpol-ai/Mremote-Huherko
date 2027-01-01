using System;
using System.Collections.Generic;
using System.Drawing;

namespace HuherkoRemote.UI.Panels
{
    /// <summary>Where a panel was that had a window of its own</summary>
    /// <param name="Bounds">Without maximizing</param>
    public sealed record FloatingPanelPlacement(Rectangle Bounds, bool IsMaximized);

    /// <summary>The panels of a session.</summary>
    /// <param name="Connections">The name of the panel for the ID of each open connection</param>
    /// <param name="Floating">By the name of the panel. The others are in the main window.</param>
    public sealed record SessionPanels(IReadOnlyDictionary<string, string> Connections, IReadOnlyDictionary<string, FloatingPanelPlacement> Floating)
    {
        public static SessionPanels Empty { get; } = new(new Dictionary<string, string>(), new Dictionary<string, FloatingPanelPlacement>());

        /// <returns>Null if it is not known.</returns>
        public string PanelOf(string connectionId) => Connections.GetValueOrDefault(connectionId);

        /// <returns>Null if the panel was in the main window.</returns>
        public FloatingPanelPlacement PlacementOf(string panel) => panel == null ? null : Floating.GetValueOrDefault(panel);
    }
}
