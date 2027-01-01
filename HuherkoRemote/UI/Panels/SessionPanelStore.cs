using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Connection;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.UI.Tabs;
using HuherkoRemote.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.UI.Panels
{
    /// <summary>
    /// Keeps in a file which panel every connection was in when the program closed. The file belongs to this computer, like
    /// the layout of the windows: the list of connections can be shared, and its Panel property stays as it is.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class SessionPanelStore(string filePath)
    {
        private const string RootName = "SessionPanels";

        public static SessionPanelStore ForSettingsFolder() => new(Path.Combine(SettingsFileInfo.SettingsPath, "sessionPanels.xml"));

        /// <returns>Empty if nothing was saved or the file is damaged. The connections then open in their usual panels.</returns>
        public SessionPanels Load()
        {
            try
            {
                if (!File.Exists(filePath)) return SessionPanels.Empty;

                XmlElement root = SecureXmlHelper.LoadXmlFromFile(filePath).DocumentElement;
                if (root?.Name != RootName) return SessionPanels.Empty;

                Dictionary<string, string> connections = [];
                Dictionary<string, FloatingPanelPlacement> floating = [];
                foreach (XmlElement element in root.ChildNodes.OfType<XmlElement>())
                {
                    string panel = element.GetAttribute("Panel");
                    if (panel.Length == 0) continue;

                    if (element.Name == "Connection" && element.GetAttribute("Id") is { Length: > 0 } id)
                        connections[id] = panel;
                    else if (element.Name == "Floating" && TryParse(element.GetAttribute("Bounds"), out Rectangle bounds))
                        floating[panel] = new FloatingPanelPlacement(bounds, element.GetAttribute("Maximized") == "true");
                }

                return new SessionPanels(connections, floating);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage($"Could not read {filePath}", ex, MessageClass.WarningMsg);
                return SessionPanels.Empty;
            }
        }

        public void Save(SessionPanels panels)
        {
            try
            {
                XElement root = new(RootName,
                    panels.Floating.Select(panel => new XElement("Floating", new XAttribute("Panel", panel.Key),
                        new XAttribute("Bounds", Format(panel.Value.Bounds)), new XAttribute("Maximized", panel.Value.IsMaximized))),
                    panels.Connections.Select(connection => new XElement("Connection", new XAttribute("Id", connection.Key), new XAttribute("Panel", connection.Value))));
                AtomicFile.WriteAllText(filePath, root.ToString());
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage($"Could not write {filePath}", ex, MessageClass.WarningMsg);
            }
        }

        /// <param name="waiting">The connections of the session before that have not been opened yet. They keep the panels they had.</param>
        public void SaveSession(IEnumerable<ConnectionWindow> windows, IEnumerable<string> waiting)
        {
            SessionPanels now = Collect(windows);
            SessionPanels before = Load();
            Dictionary<string, string> connections = new(now.Connections);
            Dictionary<string, FloatingPanelPlacement> floating = new(now.Floating);
            foreach (string id in waiting)
            {
                if (before.PanelOf(id) is not { } panel || !connections.TryAdd(id, panel)) continue;
                // A panel that is open again counts with the place it has now.
                if (!now.Connections.Values.Contains(panel) && before.PlacementOf(panel) is { } placement)
                    floating[panel] = placement;
            }

            Save(new SessionPanels(connections, floating));
        }

        internal static SessionPanels Collect(IEnumerable<ConnectionWindow> windows)
        {
            Dictionary<string, string> connections = [];
            Dictionary<string, FloatingPanelPlacement> floating = [];
            foreach (ConnectionWindow window in windows.Where(window => !window.IsDisposed))
            {
                // Also the tabs that are minimized
                string[] ids = window.connDock.Contents.OfType<ConnectionTab>().Select(IdOf).Where(id => id != null).ToArray();
                foreach (string id in ids)
                    connections.TryAdd(id, window.PanelName);
                if (ids.Length > 0 && PlacementOf(window) is { } placement)
                    floating.TryAdd(window.PanelName, placement);
            }

            return new SessionPanels(connections, floating);
        }

        private static FloatingPanelPlacement PlacementOf(ConnectionWindow window)
        {
            if (window.DockState != DockState.Float || window.DockHandler.FloatPane?.FloatWindow is not { IsDisposed: false } floatWindow) return null;

            Rectangle bounds = floatWindow.WindowState == FormWindowState.Normal ? floatWindow.Bounds : floatWindow.RestoreBounds;
            return bounds.Width > 0 && bounds.Height > 0
                ? new FloatingPanelPlacement(bounds, floatWindow.WindowState == FormWindowState.Maximized)
                : null;
        }

        // The session can have a copy of the connection, which has an ID of its own.
        private static string IdOf(ConnectionTab tab) => tab.Tag switch
        {
            InterfaceControl control => (control.OriginalInfo ?? control.Info)?.ConstantID,
            ConnectionInfo info => info.ConstantID,
            _ => null
        };

        private static string Format(Rectangle bounds) =>
            string.Join(',', new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height }.Select(value => value.ToString(CultureInfo.InvariantCulture)));

        private static bool TryParse(string text, out Rectangle bounds)
        {
            bounds = default;
            int[] values = text.Split(',')
                .Select(part => int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value : int.MinValue).ToArray();
            if (values.Length != 4 || values.Contains(int.MinValue) || values[2] <= 0 || values[3] <= 0) return false;

            bounds = new Rectangle(values[0], values[1], values[2], values[3]);
            return true;
        }
    }
}
