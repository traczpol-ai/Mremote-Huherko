using HuherkoRemote.Properties;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Security.Factories
{
    /// <summary>
    /// Builds the cryptography provider used specifically for <c>confCons.xml</c> (the connections
    /// file) — the only place the "Protect connections file with this Windows user account (DPAPI)"
    /// opt-in (<see cref="OptionsSecurityPage.UseDpapiProtection"/>) applies. Deliberately separate
    /// from <see cref="CryptoProviderFactoryFromSettings"/>, which several unrelated subsystems
    /// (the SQLite user profile store's outer encryption, the credential repository list) also
    /// depend on and which must keep using the password-derived engine/mode/KDF settings regardless
    /// of this checkbox.
    /// </summary>
    public class ConnectionsFileCryptoProviderFactory : ICryptoProviderFactory
    {
        public ICryptographyProvider Build()
        {
            // DPAPI is a distinct, explicit opt-in (Options > Security > "Protect with Windows user
            // account (DPAPI)") — it bypasses the engine/mode/KDF settings entirely, since it needs
            // none of them.
            if (Properties.OptionsSecurityPage.Default.UseDpapiProtection)
                return new DpapiCryptographyProvider();

            // The engine and mode come from the settings. The key is derived once for the file, with
            // a salt of its own for every provider built here, so each saved file gets a new one. The
            // iteration count in the settings does not apply: it is the one for stores that derive a
            // key for every value, and has to stay low enough for that.
            return new CryptoProviderFactory(Properties.OptionsSecurityPage.Default.EncryptionEngine,
                                             Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode)
                .BuildWithKeyDerivedOnce(DerivedKeyCryptographyProvider.NewSalt(), DerivedKeyCryptographyProvider.DefaultIterations);
        }
    }
}
