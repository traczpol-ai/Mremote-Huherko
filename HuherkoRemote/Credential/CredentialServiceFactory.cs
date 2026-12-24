using System.IO;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Config.Serializers.CredentialProviderSerializer;
using HuherkoRemote.Config.Serializers.CredentialSerializer;
using HuherkoRemote.Security.Factories;

namespace HuherkoRemote.Credential
{
    [SupportedOSPlatform("windows")]
    public class CredentialServiceFactory
    {
        // When we get a true CompositionRoot we can move this to that class. We should only require 1 instance of this service at a time
        public CredentialServiceFacade Build()
        {
            CryptoProviderFactoryFromSettings cryptoFromSettings = new();
            XmlCredentialPasswordEncryptorDecorator credRepoSerializer = new(cryptoFromSettings.Build(), new XmlCredentialRecordSerializer());
            XmlCredentialPasswordDecryptorDecorator credRepoDeserializer = new(new XmlCredentialRecordDeserializer());

            string credentialRepoListPath = Path.Combine(SettingsFileInfo.SettingsPath, "credentialRepositories.xml");
            FileDataProvider repoListDataProvider = new(credentialRepoListPath);
            CredentialRepositoryListLoader repoListLoader = new(repoListDataProvider, new CredentialRepositoryListDeserializer(credRepoSerializer, credRepoDeserializer));
            CredentialRepositoryListSaver repoListSaver = new(repoListDataProvider);

            return new CredentialServiceFacade(Runtime.CredentialProviderCatalog, repoListLoader, repoListSaver);
        }
    }
}