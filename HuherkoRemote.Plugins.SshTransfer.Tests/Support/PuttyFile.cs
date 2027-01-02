using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Renci.SshNet;
using Renci.SshNet.Security;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>Writes made-up keys as PuTTYgen saves them, in both versions of its format.</summary>
internal static class PuttyFile
{
    private const string Comment = "made up";

    /// <param name="version">2, or 3 with Argon2</param>
    /// <param name="passphrase">Null for a file that is not encrypted.</param>
    public static string Create(string openSshKey, int version, string passphrase)
    {
        using MemoryStream stream = new(Encoding.ASCII.GetBytes(openSshKey));
        using PrivateKeyFile file = new(stream);
        Key key = file.Key;
        byte[] privateBlob = key switch
        {
            RsaKey rsa => [.. Number(rsa.D), .. Number(rsa.P), .. Number(rsa.Q), .. Number(rsa.InverseQ)],
            EcdsaKey ecdsa => Number(new BigInteger(ecdsa.PrivateKey, isUnsigned: true, isBigEndian: true)),
            ED25519Key ed25519 => Text(ed25519.PrivateKey),
            _ => throw new NotSupportedException(),
        };
        return Create(key.ToString(), new KeyHostAlgorithm(key.ToString(), key).Data, privateBlob, version, passphrase, Argon2);
    }

    internal static string Create(string type, byte[] publicBlob, byte[] privateBlob, int version, string passphrase, Func<byte[], byte[], byte[]> argon2)
    {
        string encryption = passphrase == null ? "none" : "aes256-cbc";
        byte[] phrase = Encoding.UTF8.GetBytes(passphrase ?? "");
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] secret = passphrase != null && version == 3 ? argon2(phrase, salt) : [];
        byte[] shown = privateBlob;
        if (passphrase != null)
        {
            privateBlob = [.. privateBlob, .. SHA1.HashData(privateBlob)[..((16 - (privateBlob.Length % 16)) % 16)]];
            using Aes aes = Aes.Create();
            aes.Key = version == 3 ? secret[..32] : [.. SHA1.HashData([0, 0, 0, 0, .. phrase]), .. SHA1.HashData([0, 0, 0, 1, .. phrase])[..12]];
            shown = aes.EncryptCbc(privateBlob, version == 3 ? secret[32..48] : new byte[16], PaddingMode.None);
        }

        byte[] signed = [.. Text(Encoding.ASCII.GetBytes(type)), .. Text(Encoding.ASCII.GetBytes(encryption)), .. Text(Encoding.ASCII.GetBytes(Comment)), .. Text(publicBlob), .. Text(privateBlob)];
        byte[] mac = version == 3
            ? HMACSHA256.HashData(passphrase == null ? [] : secret[48..], signed)
            : HMACSHA1.HashData(SHA1.HashData([.. "putty-private-key-file-mac-key"u8, .. phrase]), signed);

        StringBuilder text = new();
        text.Append($"PuTTY-User-Key-File-{version}: {type}\r\nEncryption: {encryption}\r\nComment: {Comment}\r\n");
        AppendLines(text, "Public", publicBlob);
        if (secret.Length > 0)
        {
            text.Append($"Key-Derivation: Argon2id\r\nArgon2-Memory: {Argon2Memory}\r\nArgon2-Passes: {Argon2Passes}\r\nArgon2-Parallelism: 1\r\nArgon2-Salt: {Convert.ToHexStringLower(salt)}\r\n");
        }

        AppendLines(text, "Private", shown);
        text.Append($"Private-MAC: {Convert.ToHexStringLower(mac)}\r\n");
        return text.ToString();
    }

    internal const int Argon2Memory = 1024;
    internal const int Argon2Passes = 3;

    private static byte[] Argon2(byte[] passphrase, byte[] salt)
    {
        Argon2BytesGenerator generator = new();
        generator.Init(new Argon2Parameters.Builder(Argon2Parameters.Argon2id)
            .WithVersion(Argon2Parameters.Version13).WithMemoryAsKB(Argon2Memory).WithIterations(Argon2Passes).WithParallelism(1).WithSalt(salt).Build());
        byte[] result = new byte[80];
        generator.GenerateBytes(passphrase, result);
        return result;
    }

    private static void AppendLines(StringBuilder text, string name, byte[] data)
    {
        string[] lines = Convert.ToBase64String(data).Chunk(64).Select(line => new string(line)).ToArray();
        text.Append($"{name}-Lines: {lines.Length}\r\n");
        foreach (string line in lines)
        {
            text.Append(line).Append("\r\n");
        }
    }

    private static byte[] Number(BigInteger number) => Text(number.ToByteArray(isBigEndian: true));

    private static byte[] Text(byte[] data)
    {
        byte[] length = new byte[sizeof(uint)];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        return [.. length, .. data];
    }
}
