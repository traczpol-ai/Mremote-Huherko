using System;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using HuherkoRemote.App;

namespace HuherkoRemote.UI.Tabs
{
    /// <summary>
    /// Adds the title that a terminal window has, which the server can set, to the name of its tab (#774).
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class TerminalTitleOnTab : IDisposable
    {
        private const int IntervalMilliseconds = 500;
        private const int MaximumLength = 100;

        private readonly ConnectionTab _tab;
        private readonly IntPtr _terminal;
        private readonly string _tabName;
        private readonly Timer _timer = new() { Interval = IntervalMilliseconds };
        private string _shown;

        public TerminalTitleOnTab(ConnectionTab tab, IntPtr terminal)
        {
            _tab = tab ?? throw new ArgumentNullException(nameof(tab));
            _terminal = terminal;
            _tabName = tab.TabText;
            _shown = tab.TabText;
            _timer.Tick += (_, _) => Refresh();
            _timer.Start();
        }

        internal void Refresh()
        {
            // The user gave the tab another name, which stays
            if (_tab.IsDisposed || _tab.TabText != _shown)
            {
                _timer.Stop();
                return;
            }

            // For a window of another program this reads the text that Windows keeps, so it does not wait for that program
            StringBuilder title = new(512);
            _ = NativeMethods.GetWindowText(_terminal, title, title.Capacity);

            string text = Compose(_tabName, title.ToString());
            if (text == _shown) return;
            _shown = text;
            _tab.TabText = text;
        }

        /// <summary>
        /// The name of the tab stays in front, so that a server cannot pass itself off as another connection.
        /// </summary>
        internal static string Compose(string tabName, string terminalTitle)
        {
            string title = new string((terminalTitle ?? "").Where(c => !char.IsControl(c) && !IsDirectionMark(c)).ToArray()).Trim();
            if (title.Length == 0 || IsTitleOfPutty(title)) return tabName;
            if (title.Length > MaximumLength) title = title[..MaximumLength].TrimEnd() + "…";
            return $"{tabName} - {title.Replace("&", "&&")}";
        }

        // "host - PuTTY" or "PuTTY (inactive)", when the server has set no title
        private static bool IsTitleOfPutty(string title) =>
            Regex.IsMatch(title, @"(^|\s-\s)PuTTY(NG)?(\s\(inactive\))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Characters that show the text after them from right to left
        private static bool IsDirectionMark(char c) => c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';

        public void Dispose() => _timer.Dispose();
    }
}
