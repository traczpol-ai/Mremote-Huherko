using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.OpenSsl;

namespace ExternalConnectors;

/// <summary>Reads a private key in PEM format.</summary>
internal static class PemPrivateKey
{
    /// <summary>
    /// The older format of OpenSSL ("BEGIN RSA PRIVATE KEY") gives a pair, PKCS#8 ("BEGIN PRIVATE KEY", with a password
    /// "BEGIN ENCRYPTED PRIVATE KEY") only the private key.
    /// </summary>
    public static AsymmetricKeyParameter Read(PemReader reader) => reader.ReadObject() switch
    {
        AsymmetricCipherKeyPair pair => pair.Private,
        AsymmetricKeyParameter { IsPrivate: true } key => key,
        _ => throw new PemException("The text has no private key.")
    };
}
