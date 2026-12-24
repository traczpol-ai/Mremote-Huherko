using HuherkoRemote.Container;

namespace HuherkoRemote.Connection
{
    public interface IHasParent
    {
        ContainerInfo Parent { get; }

        void SetParent(ContainerInfo containerInfo);

        void RemoveParent();
    }
}