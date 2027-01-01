using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;

namespace HuherkoRemote.Tree
{
    /// <summary>
    /// Finds connections by words. Logins and the user field are not searched, and the results do not contain the description:
    /// many people write passwords there, and the results stay on the screen.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectionSearch
    {
        /// <param name="Folder">The names of the folders, without the root</param>
        internal sealed record Result(ConnectionInfo Connection, string Name, string Folder, string Hostname, ProtocolType Protocol)
        {
            // The list keeps its selection by this.
            public bool Equals(Result other) => ReferenceEquals(Connection, other?.Connection);
            public override int GetHashCode() => Connection.GetHashCode();
        }

        /// <summary>The connections in which every word is in the name, the address, the description or a folder, in the order of the list.</summary>
        internal static List<Result> Find(ConnectionTreeModel model, string text)
        {
            string[] words = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            List<Result> found = [];
            if (model == null || words.Length == 0) return found;

            foreach (ContainerInfo root in model.RootNodes)
                Find(root, "", words, found);
            return found;
        }

        private static void Find(ContainerInfo parent, string folder, string[] words, List<Result> found)
        {
            foreach (ConnectionInfo child in parent.Children.ToArray())
            {
                if (child is ContainerInfo container)
                    Find(container, folder.Length == 0 ? container.Name : $"{folder} / {container.Name}", words, found);
                else if (words.All(word => Contains(child.Name, word) || Contains(child.Hostname, word) || Contains(child.Description, word) || Contains(folder, word)))
                    found.Add(new Result(child, child.Name, folder, child.Hostname, child.Protocol));
            }
        }

        private static bool Contains(string text, string word) => text?.Contains(word, StringComparison.CurrentCultureIgnoreCase) == true;
    }
}
