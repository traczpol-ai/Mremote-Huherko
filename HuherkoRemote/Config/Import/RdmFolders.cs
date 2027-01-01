using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using HuherkoRemote.Container;

namespace HuherkoRemote.Config.Import
{
    /// <summary>Makes folders of the groups of Remote Desktop Manager, which are paths with backslashes.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class RdmFolders(ContainerInfo root)
    {
        /// <summary>
        /// Folders are walked recursively, and a connections file with much deeper ones cannot be opened again.
        /// </summary>
        internal const int MaxDepth = 100;

        private readonly Dictionary<string, ContainerInfo> _folders = new(StringComparer.Ordinal);

        internal static string[] Split(string group) => group.Split('\\', StringSplitOptions.RemoveEmptyEntries);

        /// <returns>The root if the path is empty.</returns>
        internal ContainerInfo GetOrAdd(IEnumerable<string> path)
        {
            ContainerInfo folder = root;
            string key = "";
            foreach (string name in path)
            {
                key += "\\" + name;
                if (!_folders.TryGetValue(key, out ContainerInfo next))
                {
                    next = new ContainerInfo { Name = name };
                    folder.AddChild(next);
                    _folders.Add(key, next);
                }

                folder = next;
            }

            return folder;
        }
    }
}
