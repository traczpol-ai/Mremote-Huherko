using System.Buffers.Binary;
using System.Text;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.OpenSsl;
using Renci.SshNet;
using Renci.SshNet.Security;
using BigInteger = System.Numerics.BigInteger;

namespace ExternalConnectors;

/// <summary>Why a private key of a vault cannot be used.</summary>
public enum PrivateKeyProblem
{
    Unreadable,
    Passphrase,
    Unsupported,
    TooShort
}

/// <summary>Neither the message nor anything else in it contains a part of the key or the passphrase.</summary>
public sealed class VaultPrivateKeyException(PrivateKeyProblem problem) : Exception($"The private key cannot be used: {problem}")
{
    public PrivateKeyProblem Problem { get; } = problem;
}

/// <summary>
/// A private key for SSH as a password vault keeps it: PEM (PKCS#8 or the older formats of OpenSSL), the format of OpenSSH or
/// a file of PuTTY, with its passphrase if it has one.
/// </summary>
public sealed class VaultPrivateKey
{
    private const int ShortestRsaKey = 2048;
    private const string OpenSshHeader = "-----BEGIN OPENSSH ";

    private readonly string _text;
    private readonly string? _passphrase;

    private VaultPrivateKey(string text, string? passphrase)
    {
        _text = text;
        _passphrase = string.IsNullOrEmpty(passphrase) ? null : passphrase;
    }

    /// <summary>Returns null if the vault has no key.</summary>
    public static VaultPrivateKey? From(string? text, string? passphrase = null) =>
        string.IsNullOrWhiteSpace(text) ? null : new VaultPrivateKey(text.Trim(), passphrase);

    private bool IsPuttyFile => _text.StartsWith(PuttyKeyFile.FirstLine, StringComparison.Ordinal);

    /// <summary>
    /// The key as a file of PuTTY without a passphrase. Only a file of PuTTY whose passphrase the vault does not know stays as
    /// it is: PuTTY asks for the passphrase. The caller clears the bytes after use.
    /// </summary>
    /// <exception cref="VaultPrivateKeyException">The key cannot be used.</exception>
    public byte[] ToPuttyFile()
    {
        if (IsPuttyFile && _passphrase == null) return Encoding.UTF8.GetBytes(_text + "\r\n");

        Key key;
        try
        {
            key = IsPuttyFile || _text.StartsWith(OpenSshHeader, StringComparison.Ordinal) ? ReadWithSshNet() : ReadPem();
        }
        catch (Exception ex) when (ex is not VaultPrivateKeyException)
        {
            // What the libraries throw could quote the key, so it is not kept.
            throw new VaultPrivateKeyException(IsEncrypted() ? PrivateKeyProblem.Passphrase : PrivateKeyProblem.Unreadable);
        }

        using (key as IDisposable)
        {
            if (key is RsaKey && key.KeyLength < ShortestRsaKey) throw new VaultPrivateKeyException(PrivateKeyProblem.TooShort);
            return PuttyKeyFile.Write(key);
        }
    }

    /// <summary>The key itself must not get into a log or a message by mistake.</summary>
    public override string ToString() => "(private key)";

    private Key ReadWithSshNet()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(_text + "\n");
        try
        {
            using MemoryStream stream = new(bytes);
            // Not disposed: that would dispose the key.
            return new PrivateKeyFile(stream, _passphrase).Key;
        }
        finally
        {
            Array.Clear(bytes);
        }
    }

    private Key ReadPem()
    {
        using StringReader text = new(_text);
        using PemReader reader = new(text, new Passphrase(_passphrase));
        switch (PemPrivateKey.Read(reader))
        {
            case RsaPrivateCrtKeyParameters rsa:
                return new RsaKey(Number(rsa.Modulus), Number(rsa.PublicExponent), Number(rsa.Exponent), Number(rsa.P), Number(rsa.Q), Number(rsa.QInv));
            case Ed25519PrivateKeyParameters ed25519:
                return new ED25519Key(ed25519.GetEncoded());
            case ECPrivateKeyParameters { PublicKeyParamSet: { } curve } ec when IsNistCurve(curve.Id):
                // A key in PEM format need not contain its public part.
                byte[] point = ec.Parameters.G.Multiply(ec.D).Normalize().GetEncoded(compressed: false);
                return new EcdsaKey(curve.Id, point, ec.D.ToByteArrayUnsigned());
            default:
                throw new VaultPrivateKeyException(PrivateKeyProblem.Unsupported);
        }
    }

    private static bool IsNistCurve(string curve) => curve is "1.2.840.10045.3.1.7" or "1.3.132.0.34" or "1.3.132.0.35";

    private static BigInteger Number(Org.BouncyCastle.Math.BigInteger number) => new(number.ToByteArray(), isBigEndian: true);

    private bool IsEncrypted()
    {
        if (IsPuttyFile) return !_text.Contains("Encryption: none", StringComparison.Ordinal);
        if (!_text.StartsWith(OpenSshHeader, StringComparison.Ordinal)) return _text.Contains("ENCRYPTED", StringComparison.Ordinal);

        // After a fixed text comes the name of the cipher: openssh-key-v1, a zero, the length of the name, the name.
        string data = string.Concat(_text.Split('\n').Skip(1).TakeWhile(line => !line.StartsWith('-')).Select(line => line.Trim()));
        ReadOnlySpan<byte> magic = "openssh-key-v1\0"u8;
        byte[] bytes = new byte[data.Length];
        return Convert.TryFromBase64String(data, bytes, out int length)
               && bytes.AsSpan(0, length).StartsWith(magic)
               && length >= magic.Length + 8
               && !(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(magic.Length)) == 4 && bytes.AsSpan(magic.Length + 4, 4).SequenceEqual("none"u8));
    }

    private sealed class Passphrase(string? text) : IPasswordFinder
    {
        public char[] GetPassword() => text?.ToCharArray() ?? throw new VaultPrivateKeyException(PrivateKeyProblem.Passphrase);
    }
}
