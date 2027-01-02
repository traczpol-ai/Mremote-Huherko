using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Renci.SshNet.Security;

namespace ExternalConnectors;

/// <summary>
/// Writes a private key as PuTTY reads it: a PPK file, version 2, not encrypted. Every version of PuTTY with SSH-2 reads
/// version 2, and without encryption version 3 protects nothing more.
/// </summary>
internal static class PuttyKeyFile
{
    public const string FirstLine = "PuTTY-User-Key-File-";

    private const string Encryption = "none";
    private const string Comment = "imported-openssh-key";
    private const int LineLength = 64;

    /// <summary>The bytes of the file. The caller clears them after use.</summary>
    /// <exception cref="NotSupportedException">The kind of the key has no such file.</exception>
    public static byte[] Write(Key key)
    {
        // The algorithm of an RSA key is ssh-rsa here, whatever hash the signature uses.
        string algorithm = key.ToString() ?? throw new NotSupportedException("The key has no type.");
        byte[] publicBlob = new KeyHostAlgorithm(algorithm, key).Data;
        byte[] privateBlob = key switch
        {
            RsaKey rsa => Join(MpInt(rsa.D), MpInt(rsa.P), MpInt(rsa.Q), MpInt(rsa.InverseQ)),
            EcdsaKey { PrivateKey: { } secret } => MpInt(new BigInteger(secret, isUnsigned: true, isBigEndian: true)),
            ED25519Key ed25519 => Prefixed(ed25519.PrivateKey.AsSpan(0, 32)),
            _ => throw new NotSupportedException($"A key of the type {algorithm} is not supported.")
        };
        try
        {
            return Write(algorithm, publicBlob, privateBlob);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateBlob);
        }
    }

    internal static byte[] Write(string algorithm, byte[] publicBlob, byte[] privateBlob)
    {
        byte[] signed = Join(Prefixed(Encoding.ASCII.GetBytes(algorithm)), Prefixed(Encoding.ASCII.GetBytes(Encryption)), Prefixed(Encoding.ASCII.GetBytes(Comment)),
                             Prefixed(publicBlob), Prefixed(privateBlob));
        // Fixed by the format. Without a passphrase it only finds damage.
        byte[] mac = HMACSHA1.HashData(SHA1.HashData("putty-private-key-file-mac-key"u8), signed);
        CryptographicOperations.ZeroMemory(signed);

        using MemoryStream file = new(8192);
        WriteLine(file, $"{FirstLine}2: {algorithm}");
        WriteLine(file, $"Encryption: {Encryption}");
        WriteLine(file, $"Comment: {Comment}");
        WriteBase64(file, "Public-Lines", publicBlob);
        WriteBase64(file, "Private-Lines", privateBlob);
        WriteLine(file, $"Private-MAC: {Convert.ToHexStringLower(mac)}");
        byte[] bytes = file.ToArray();
        CryptographicOperations.ZeroMemory(file.GetBuffer());
        return bytes;
    }

    private static void WriteLine(MemoryStream file, string line) => file.Write(Encoding.ASCII.GetBytes(line + "\r\n"));

    private static void WriteBase64(MemoryStream file, string name, byte[] data)
    {
        byte[] text = new byte[Base64.GetMaxEncodedToUtf8Length(data.Length)];
        Base64.EncodeToUtf8(data, text, out _, out int length);
        WriteLine(file, $"{name}: {((length + LineLength - 1) / LineLength).ToString(CultureInfo.InvariantCulture)}");
        for (int start = 0; start < length; start += LineLength)
        {
            file.Write(text.AsSpan(start, Math.Min(LineLength, length - start)));
            file.Write("\r\n"u8);
        }

        CryptographicOperations.ZeroMemory(text);
    }

    // An mpint of RFC 4251 is what BigInteger writes: big-endian, and with a zero in front if the first bit is set.
    private static byte[] MpInt(BigInteger number) => Prefixed(number.ToByteArray(isBigEndian: true));

    private static byte[] Prefixed(ReadOnlySpan<byte> data)
    {
        byte[] result = new byte[sizeof(uint) + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(result, (uint)data.Length);
        data.CopyTo(result.AsSpan(sizeof(uint)));
        return result;
    }

    private static byte[] Join(params byte[][] parts)
    {
        byte[] result = new byte[parts.Sum(part => part.Length)];
        int position = 0;
        foreach (byte[] part in parts)
        {
            part.CopyTo(result, position);
            position += part.Length;
        }

        return result;
    }
}
