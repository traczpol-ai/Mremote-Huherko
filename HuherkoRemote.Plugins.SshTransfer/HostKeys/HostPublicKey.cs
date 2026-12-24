using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// A public host key of an SSH server in its wire format. Two keys are equal only if all bytes are equal.
/// </summary>
internal sealed class HostPublicKey : IEquatable<HostPublicKey>
{
    private const int MaxBlobLength = 16 * 1024;

    private readonly byte[] _blob;

    private HostPublicKey(string keyType, byte[] blob)
    {
        KeyType = keyType;
        _blob = blob;
        Fingerprint = ComputeFingerprint(blob);
    }

    /// <summary>The key type written in the key itself, for example "ssh-ed25519" or "ssh-rsa".</summary>
    public string KeyType { get; }

    /// <summary>"SHA256:" followed by the unpadded Base64 of the SHA-256 hash of the key.</summary>
    public string Fingerprint { get; }

    public static string ComputeFingerprint(byte[] blob) =>
        "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');

    public static bool IsSupportedKeyType(string keyType) => keyType is
        "ssh-ed25519" or "ecdsa-sha2-nistp256" or "ecdsa-sha2-nistp384" or "ecdsa-sha2-nistp521" or "ssh-rsa";

    /// <summary>Host key algorithm names which may be negotiated. Certificate algorithms are not supported.</summary>
    public static bool IsSupportedHostKeyAlgorithm(string algorithm) =>
        algorithm is "rsa-sha2-512" or "rsa-sha2-256" || IsSupportedKeyType(algorithm);

    /// <summary>The host key algorithms which use a key of the given type, preferred first.</summary>
    public static IReadOnlyList<string> GetHostKeyAlgorithms(string keyType) =>
        keyType == "ssh-rsa" ? new[] { "rsa-sha2-512", "rsa-sha2-256", "ssh-rsa" } : new[] { keyType };

    public static bool IsAlgorithmForKeyType(string algorithm, string keyType) =>
        GetHostKeyAlgorithms(keyType).Contains(algorithm);

    public static bool TryParse(byte[]? blob, [NotNullWhen(true)] out HostPublicKey? key)
    {
        key = null;
        if (blob is null || blob.Length > MaxBlobLength)
        {
            return false;
        }

        int offset = 0;
        if (!TryReadField(blob, ref offset, out byte[] typeField))
        {
            return false;
        }

        string keyType = Encoding.ASCII.GetString(typeField);
        List<byte[]> fields = [];
        while (offset < blob.Length)
        {
            if (!TryReadField(blob, ref offset, out byte[] field))
            {
                return false;
            }

            fields.Add(field);
        }

        bool wellFormed = keyType switch
        {
            "ssh-ed25519" => fields.Count == 1 && fields[0].Length == 32,
            "ssh-rsa" => fields.Count == 2 && fields[0].Length > 0 && fields[1].Length > 0,
            "ecdsa-sha2-nistp256" => IsEcdsaKey(fields, "nistp256", 32),
            "ecdsa-sha2-nistp384" => IsEcdsaKey(fields, "nistp384", 48),
            "ecdsa-sha2-nistp521" => IsEcdsaKey(fields, "nistp521", 66),
            _ => false,
        };

        if (!wellFormed)
        {
            return false;
        }

        key = new HostPublicKey(keyType, (byte[])blob.Clone());
        return true;
    }

    public string ToBase64() => Convert.ToBase64String(_blob);

    public bool Equals(HostPublicKey? other) => other is not null && _blob.AsSpan().SequenceEqual(other._blob);

    public override bool Equals(object? obj) => Equals(obj as HostPublicKey);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Fingerprint);

    public override string ToString() => $"{KeyType} {Fingerprint}";

    private static bool IsEcdsaKey(List<byte[]> fields, string curve, int coordinateLength) =>
        fields.Count == 2 &&
        Encoding.ASCII.GetString(fields[0]) == curve &&
        fields[1].Length == 1 + (2 * coordinateLength) &&
        fields[1][0] == 0x04;

    private static bool TryReadField(byte[] data, ref int offset, out byte[] field)
    {
        field = [];
        if (data.Length - offset < 4)
        {
            return false;
        }

        uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));
        if (length > (uint)(data.Length - offset - 4))
        {
            return false;
        }

        field = data.AsSpan(offset + 4, (int)length).ToArray();
        offset += 4 + (int)length;
        return true;
    }
}
