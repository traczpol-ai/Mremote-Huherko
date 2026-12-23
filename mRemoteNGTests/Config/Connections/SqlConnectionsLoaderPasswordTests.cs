using System;
using System.Linq;
using System.Security;
using mRemoteNG.Config.Connections;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Sql;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using mRemoteNG.Tools;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Connections;

public class SqlConnectionsLoaderPasswordTests
{
    // "ThisIsProtected" under "Password", with an IV for which the default password "mR3m" passes the
    // padding check too and decrypts it to nonsense.
    private const string MarkerPassingTheDefaultPassword = "vKqMGZfOawF0RPw5ZjpJm69SkakxESgvtVwgnJET2lc=";

    [Test]
    public void ThePasswordIsAskedForWhenTheDefaultOneOnlyPassesThePadding()
    {
        int prompts = 0;

        Optional<SecureString> key = GetKey(MarkerPassingTheDefaultPassword, () =>
        {
            prompts++;
            return "Password".ConvertToSecureString();
        });

        Assert.That(prompts, Is.EqualTo(1));
        Assert.That(key.Single().ConvertToUnsecureString(), Is.EqualTo("Password"));
    }

    [Test]
    public void WithoutThePasswordThereIsNoKey()
    {
        Assert.That(GetKey(MarkerPassingTheDefaultPassword, () => Optional<SecureString>.Empty).Any(), Is.False);
    }

    [Test]
    public void ADatabaseWithoutAPasswordOpensWithoutAsking()
    {
        string marker = new LegacyRijndaelCryptographyProvider().Encrypt("ThisIsNotProtected", "mR3m".ConvertToSecureString());

        Optional<SecureString> key = GetKey(marker, () => throw new InvalidOperationException("Nobody should be asked."));

        Assert.That(key.Single().ConvertToUnsecureString(), Is.EqualTo("mR3m"));
    }

    private static Optional<SecureString> GetKey(string marker, Func<Optional<SecureString>> requestor) =>
        SqlConnectionsLoader.GetDecryptionKey(new SqlConnectionListMetaData { Protected = marker }, requestor);
}
