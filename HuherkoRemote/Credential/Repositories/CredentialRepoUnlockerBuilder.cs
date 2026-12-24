using System.Collections.Generic;

namespace HuherkoRemote.Credential.Repositories
{
    public class CredentialRepoUnlockerBuilder
    {
        public CompositeRepositoryUnlocker Build(IEnumerable<ICredentialRepository> repos)
        {
            return new CompositeRepositoryUnlocker(repos);
        }
    }
}