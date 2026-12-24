using HuherkoRemote.Security.SymmetricEncryption;
using System.Runtime.Versioning;

namespace HuherkoRemote.Security.Factories
{
    [SupportedOSPlatform("windows")]
    public class LegacyInsecureCryptoProviderFactory : ICryptoProviderFactory
    {
        public ICryptographyProvider Build()
        {
            return new LegacyRijndaelCryptographyProvider();
        }
    }
}