using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using HuherkoRemote.UI.Controls.ModelList;
using HuherkoRemote.Credential;
using HuherkoRemote.Credential.Repositories;
using HuherkoRemote.Tools.CustomCollections;

namespace HuherkoRemote.UI.Controls
{
    public partial class CredentialRepositoryListView : UserControl
    {
        private ICredentialRepositoryList _credentialRepositoryList = new CredentialRepositoryList();

        public ICredentialRepositoryList CredentialRepositoryList
        {
            get => _credentialRepositoryList;
            set
            {
                _credentialRepositoryList.RepositoriesUpdated -= OnRepositoriesUpdated;
                _credentialRepositoryList = value;
                SetListObjects(CredentialRepositoryList.CredentialProviders);
                listView.AutoResizeColumns();
                _credentialRepositoryList.RepositoriesUpdated += OnRepositoriesUpdated;
            }
        }

        public Func<ICredentialRepository, bool> RepositoryFilter { get; set; }
        public ICredentialRepository SelectedRepository => GetSelectedRepository();
        public Func<ICredentialRepository, bool> DoubleClickHandler { get; set; }

        public CredentialRepositoryListView()
        {
            InitializeComponent();
            SetupListView();
        }

        public void RefreshObjects()
        {
            List<ICredentialRepository> repos = CredentialRepositoryList.CredentialProviders.ToList();
            listView.RefreshObjects(repos);
        }

        private void SetupListView()
        {
            columnTitle.AspectGetter = rowObject => ((ICredentialRepository)rowObject).Config.Title;
            columnProvider.AspectGetter = rowObject => ((ICredentialRepository)rowObject).Config.TypeName;
            columnSource.AspectGetter = rowObject => ((ICredentialRepository)rowObject).Config.Source;
            columnId.AspectGetter = rowObject => ((ICredentialRepository)rowObject).Config.Id;
            columnIsLoaded.AspectGetter = rowObject => ((ICredentialRepository)rowObject).IsLoaded;
            SetListObjects(CredentialRepositoryList.CredentialProviders);
            listView.SelectionChanged += (sender, args) => RaiseSelectionChangedEvent();
            listView.MouseDoubleClick += ListView_MouseDoubleClick;
        }

        private void OnRepositoriesUpdated(object sender, CollectionUpdatedEventArgs<ICredentialRepository> args)
        {
            SetListObjects(CredentialRepositoryList.CredentialProviders);
        }

        private void SetListObjects(IEnumerable<ICredentialRepository> repositories)
        {
            IEnumerable<ICredentialRepository> filteredRepositories = RepositoryFilter == null ? repositories : repositories.Where(RepositoryFilter);
            listView.SetObjects(filteredRepositories);
        }

        private void ListView_MouseDoubleClick(object sender, MouseEventArgs mouseEventArgs)
        {
            if (mouseEventArgs.Clicks < 2) return;
            if (listView.GetModelObjectAt(mouseEventArgs.X, mouseEventArgs.Y) is not ICredentialRepository clickedNode) return;
            DoubleClickHandler?.Invoke(clickedNode);
        }

        private ICredentialRepository GetSelectedRepository()
        {
            return listView.SelectedObject as ICredentialRepository;
        }

        public event EventHandler SelectionChanged;

        private void RaiseSelectionChangedEvent()
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _credentialRepositoryList.RepositoriesUpdated -= OnRepositoriesUpdated;
                components?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}