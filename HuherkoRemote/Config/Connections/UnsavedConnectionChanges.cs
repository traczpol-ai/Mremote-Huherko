using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>
    /// Knows whether the open connections were changed since they were last loaded or saved. Saving
    /// them unchanged would only push the backups of real changes out.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class UnsavedConnectionChanges
    {
        private ConnectionTreeModel _model;

        // Saves can end on another thread.
        private volatile bool _exist;

        public bool Exist => _exist;

        public UnsavedConnectionChanges(ConnectionsService connectionsService)
        {
            ArgumentNullException.ThrowIfNull(connectionsService);
            connectionsService.ConnectionsLoaded += OnLoaded;
            connectionsService.ConnectionsSaved += OnSaved;
            Follow(connectionsService.ConnectionTreeModel);
        }

        private void OnLoaded(object sender, ConnectionsLoadedEventArgs args)
        {
            Follow(args.NewConnectionTreeModel);
            _exist = false;
        }

        private void OnSaved(object sender, ConnectionsSavedEventArgs args)
        {
            if (ReferenceEquals(args.ModelThatWasSaved, _model))
                _exist = false;
        }

        private void Follow(ConnectionTreeModel model)
        {
            if (_model != null)
            {
                _model.CollectionChanged -= OnCollectionChanged;
                _model.PropertyChanged -= OnPropertyChanged;
            }

            _model = model;
            if (_model == null) return;

            _model.CollectionChanged += OnCollectionChanged;
            _model.PropertyChanged += OnPropertyChanged;
        }

        private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs args) => _exist = true;

        private void OnPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            // Opening and closing a session changes nothing that is saved.
            if (args.PropertyName != nameof(ConnectionInfo.OpenConnections))
                _exist = true;
        }
    }
}
