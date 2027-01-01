using System;
using System.Linq;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>Files the user has not been told about yet, kept in a setting so that they are also reported after a restart.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class PendingPaths(Func<string> read, Action<string> write)
    {
        // Not allowed in a Windows path.
        private const char Separator = '|';

        private readonly object _lock = new();

        public void Add(string path)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            lock (_lock)
            {
                string[] pending = All();
                if (!pending.Contains(path, StringComparer.OrdinalIgnoreCase)) write(string.Join(Separator, pending.Append(path)));
            }
        }

        public void Remove(string path)
        {
            lock (_lock) write(string.Join(Separator, All().Where(other => !other.Equals(path, StringComparison.OrdinalIgnoreCase))));
        }

        /// <summary>The files, one in each line, or null when there are none. Each one is returned once.</summary>
        public string Take()
        {
            lock (_lock)
            {
                string[] pending = All();
                if (pending.Length == 0) return null;
                write("");
                return string.Join(Environment.NewLine, pending);
            }
        }

        private string[] All() => (read() ?? "").Split(Separator, StringSplitOptions.RemoveEmptyEntries);
    }
}
