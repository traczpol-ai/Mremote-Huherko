using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Tests.Load;

/// <summary>Made-up connection lists.</summary>
[SupportedOSPlatform("windows")]
internal static class ConnectionTrees
{
    /// <summary>Folders of <paramref name="folderSize"/> connections, and 20 of these folders in each top folder.</summary>
    /// <param name="count">The number of connections and folders together, without the root.</param>
    public static ConnectionTreeModel Create(int count, int folderSize = 50)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        ContainerInfo top = null, folder = null;
        int nodes = 0, connections = 0, folders = 0;
        while (nodes < count)
        {
            if (folder == null || folder.Children.Count == folderSize)
            {
                if (folders++ % 20 == 0)
                {
                    top = new ContainerInfo { Name = $"Site {folders / 20}" };
                    root.AddChild(top);
                    if (++nodes == count) break;
                }

                folder = new ContainerInfo { Name = $"Rack {folders}" };
                top.AddChild(folder);
                if (++nodes == count) break;
            }

            folder.AddChild(CreateConnection(connections++));
            nodes++;
        }

        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        return model;
    }

    public static ConnectionInfo CreateConnection(int number)
    {
        ConnectionInfo connection = new()
        {
            Name = $"server-{number:D6}",
            Hostname = $"10.{number / 65536}.{number / 256 % 256}.{number % 256}",
            Description = number % 100 == 0 ? "database" : "Łódź, web server",
            Protocol = number % 2 == 0 ? ProtocolType.RDP : ProtocolType.SSH2,
            Username = $"user{number}",
            Password = $"made-up {number}"
        };
        connection.Inheritance.TurnOffInheritanceCompletely();
        return connection;
    }

    public static ConnectionInfo[] ConnectionsOf(ConnectionTreeModel model) =>
        Connections(model.GetRecursiveChildList());

    public static ConnectionInfo[] ConnectionsOf(ContainerInfo folder) =>
        Connections(folder.GetRecursiveChildList());

    /// <summary>What a file has to bring back. A few properties of every connection, not only their number.</summary>
    public static IEnumerable<string> Summary(IEnumerable<ConnectionInfo> connections, bool withPassword = true) =>
        connections.Select(c => $"{c.Parent.Name}|{c.Name}|{c.Hostname}|{c.Description}|{c.Protocol}|{c.Username}|{(withPassword ? c.Password : "")}");

    private static ConnectionInfo[] Connections(IEnumerable<ConnectionInfo> nodes) =>
        nodes.Where(node => node is not ContainerInfo).ToArray();
}
