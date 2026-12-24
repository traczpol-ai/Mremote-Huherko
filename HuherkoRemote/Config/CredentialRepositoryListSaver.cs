using System;
using System.Collections.Generic;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.CredentialProviderSerializer;
using HuherkoRemote.Credential;

namespace HuherkoRemote.Config
{
    public class CredentialRepositoryListSaver : ISaver<IEnumerable<ICredentialRepository>>
    {
        private readonly IDataProvider<string> _dataProvider;

        public CredentialRepositoryListSaver(IDataProvider<string> dataProvider)
        {
            if (dataProvider == null)
                throw new ArgumentNullException(nameof(dataProvider));

            _dataProvider = dataProvider;
        }

        public void Save(IEnumerable<ICredentialRepository> repositories, string propertyNameTrigger = "")
        {
            CredentialRepositoryListSerializer serializer = new();
            string data = serializer.Serialize(repositories);
            _dataProvider.Save(data);
        }
    }
}