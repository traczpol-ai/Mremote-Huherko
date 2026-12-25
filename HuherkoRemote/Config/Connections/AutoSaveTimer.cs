using System;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Properties;

namespace HuherkoRemote.Config.Connections
{
    [SupportedOSPlatform("windows")]
    internal static class AutoSaveTimer
    {
        private const int MillisecondsPerMinute = 60000;

        /// <summary>
        /// Sets the timer to the number of minutes that the options show and administrators set.
        /// Zero turns it off.
        /// </summary>
        internal static void ApplyOptions(Timer timer)
        {
            int minutes = OptionsBackupPage.Default.AutoSaveEveryMinutes;
            if (minutes > 0)
                timer.Interval = Math.Min(minutes, int.MaxValue / MillisecondsPerMinute) * MillisecondsPerMinute;
            timer.Enabled = minutes > 0;
        }
    }
}
