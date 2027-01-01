using System;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>
    /// Why the connections are saved. The options say for each reason whether a backup is made.
    /// Requests that are held back and saved together can have more than one.
    /// </summary>
    [Flags]
    public enum ConnectionsSaveReason
    {
        None = 0,
        Save = 1,
        Edit = 2,
        Exit = 4,

        /// <summary>With <see cref="Save"/>: on a timer, so nobody waits for the result.</summary>
        Timer = 8
    }
}
