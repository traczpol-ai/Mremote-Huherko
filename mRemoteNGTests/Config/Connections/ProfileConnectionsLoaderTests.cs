using System;
using System.IO;
using System.Runtime.Versioning;
using mRemoteNG.App;
using mRemoteNG.Config.Connections;
using mRemoteNG.Config.UserProfiles;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using mRemoteNGTests.Properties;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Connections;

[SupportedOSPlatform("windows")]
[NonParallelizable]
public class ProfileConnectionsLoaderTests
{
    // Loading nothing would lead to an offer to create new connections, over the ones in the profile.
    [Test]
    public void ConnectionsProtectedWithAPasswordAreRefused()
    {
        string databasePath = Path.Combine(Path.GetTempPath(), $"mremoteng_profile_loader_{Guid.NewGuid()}.db");
        bool wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        try
        {
            using EncryptedSqliteConnectionProfileProvider provider = new(
                databasePath,
                new AeadCryptographyProvider { KeyDerivationIterations = 10_000 },
                "profile password".ConvertToSecureString(),
                ProfileAccessLevel.Write);
            provider.Save(Resources.confCons_v2_6_passwordis_Password);

            Assert.That(() => new ProfileConnectionsLoader(provider).Load(), Throws.TypeOf<EncryptionException>());
        }
        finally
        {
            Runtime.ConnectionsService.IsConnectionsFileLoaded = wasLoaded;
            File.Delete(databasePath);
        }
    }
}
