using System;
using System.Collections.Generic;
using System.Security;
using HuherkoRemote.Credential.Repositories;
using HuherkoRemote.Tools.CustomCollections;


namespace HuherkoRemote.Credential
{
    public interface ICredentialRepository
    {
        ICredentialRepositoryConfig Config { get; }
        IList<ICredentialRecord> CredentialRecords { get; }
        bool IsLoaded { get; }
        void LoadCredentials(SecureString key);
        void SaveCredentials(SecureString key);
        void UnloadCredentials();
        event EventHandler? RepositoryConfigUpdated;
        event EventHandler<CollectionUpdatedEventArgs<ICredentialRecord>>? CredentialsUpdated;
    }
}