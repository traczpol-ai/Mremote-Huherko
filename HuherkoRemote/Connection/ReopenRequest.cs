using System;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using HuherkoRemote.UI.Panels;

namespace HuherkoRemote.Connection
{
    /// <summary>How a connection of the previous session is opened again.</summary>
    /// <param name="PanelName">The panel that it was in, or null to choose one as usual</param>
    /// <param name="FloatingPanel">Where that panel was if it had a window of its own, or null</param>
    /// <param name="MayAsk">False leaves the connection closed if the user would have to answer something first.</param>
    /// <param name="WhenReady">
    /// Completes when a question can be shown, or with false if the program closes. Null does not wait.
    /// </param>
    [SupportedOSPlatform("windows")]
    public sealed record ReopenRequest(string PanelName = null, FloatingPanelPlacement FloatingPanel = null, bool MayAsk = true,
                                       Func<Task<bool>> WhenReady = null);

    public enum ReopenResult
    {
        Connected,

        /// <summary>It failed, was closed, or did not answer in time.</summary>
        NotConnected,

        /// <summary>The user did not want to answer a question that came before.</summary>
        Cancelled,

        /// <summary>It was not tried, because there was a question and <see cref="ReopenRequest.MayAsk"/> was false.</summary>
        NeedsAnswer
    }
}
