using System;

namespace HuherkoRemote.Tools.CustomCollections
{
    public interface INotifyCollectionUpdated<T>
    {
        event EventHandler<CollectionUpdatedEventArgs<T>> CollectionUpdated;
    }
}