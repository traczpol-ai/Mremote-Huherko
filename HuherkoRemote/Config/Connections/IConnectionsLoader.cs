using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Connections
{
    public interface IConnectionsLoader
    {
        ConnectionTreeModel Load();
    }
}