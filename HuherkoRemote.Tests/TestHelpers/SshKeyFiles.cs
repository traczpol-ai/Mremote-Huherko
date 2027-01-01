using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Utilities.IO.Pem;
using Renci.SshNet;
using Renci.SshNet.Security;
using Pkcs8Generator = Org.BouncyCastle.OpenSsl.Pkcs8Generator;

namespace HuherkoRemote.Tests.TestHelpers;

public enum SshKeyFormat
{
    /// <summary>What ssh-keygen writes by default.</summary>
    OpenSsh,

    /// <summary>The older format of OpenSSL, such as "BEGIN RSA PRIVATE KEY". There is none for Ed25519.</summary>
    Pem,

    Pkcs8
}

/// <summary>Creates keys with the ssh-keygen of Windows, in a folder that is deleted again.</summary>
internal sealed class SshKeyFiles : IDisposable
{
    private const string PbeWithSha1And3KeyTripleDes = "1.2.840.113549.1.12.1.3";

    private static readonly string Program = Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh-keygen.exe");

    private readonly string _folder = Directory.CreateTempSubdirectory("huherko ssh keys ").FullName;

    /// <summary>All kinds and formats that are supported, each also with a passphrase.</summary>
    public static IEnumerable<TestCaseData> Supported()
    {
        foreach ((string kind, int bits) in new[] { ("ed25519", 256), ("ecdsa", 256), ("ecdsa", 384), ("ecdsa", 521), ("rsa", 2048), ("rsa", 3072) })
        foreach (SshKeyFormat format in Enum.GetValues<SshKeyFormat>().Where(format => kind != "ed25519" || format != SshKeyFormat.Pem))
        foreach (string phrase in new[] { "", "made-up phrase" })
            yield return new TestCaseData(kind, bits, format, phrase);
    }

    /// <returns>The private key, and the public one as the server gets it.</returns>
    public (string Private, byte[] Public) Create(string kind, int bits, SshKeyFormat format, string phrase = "")
    {
        string file = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
        bool isEd25519 = kind == "ed25519";
        List<string> arguments = ["-q", "-t", kind, "-b", bits.ToString(), "-N", isEd25519 && format == SshKeyFormat.Pkcs8 ? "" : phrase, "-C", "made up", "-f", file];
        if (!isEd25519 && format != SshKeyFormat.OpenSsh) arguments.AddRange(["-m", format == SshKeyFormat.Pem ? "PEM" : "PKCS8"]);

        ProcessStartInfo start = new(Program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        arguments.ForEach(start.ArgumentList.Add);
        using Process process = Process.Start(start)!;
        string error = process.StandardError.ReadToEnd();
        Assert.That(process.WaitForExit(60_000), Is.True, "ssh-keygen did not finish");
        Assert.That(process.ExitCode, Is.Zero, error);

        string key = File.ReadAllText(file);
        byte[] publicKey = Convert.FromBase64String(File.ReadAllText(file + ".pub").Split(' ')[1]);
        // ssh-keygen writes Ed25519 keys only in its own format, 1Password gives them as PKCS#8.
        return (isEd25519 && format == SshKeyFormat.Pkcs8 ? Ed25519AsPkcs8(key, phrase) : key, publicKey);
    }

    /// <summary>Checks that a PuTTY file, without a passphrase, holds both halves of the key.</summary>
    public static void AssertPuttyFile(byte[] file, byte[] expectedPublicKey)
    {
        string text = Encoding.ASCII.GetString(file);
        Assert.That(text, Does.StartWith("PuTTY-User-Key-File-2: ").And.Contain("\r\nEncryption: none\r\n"));

        // The library checks the MAC of the file, and the signature needs the private half.
        using MemoryStream stream = new(file);
        using PrivateKeyFile key = new(stream);
        HostAlgorithm algorithm = key.HostKeyAlgorithms.First();
        Assert.That(algorithm.Data, Is.EqualTo(expectedPublicKey));
        byte[] data = [1, 2, 3];
        Assert.That(algorithm.VerifySignature(data, algorithm.Sign(data)), Is.True);
    }

    private static string Ed25519AsPkcs8(string openSshKey, string phrase)
    {
        using MemoryStream stream = new(Encoding.ASCII.GetBytes(openSshKey));
        using PrivateKeyFile file = new(stream);
        Ed25519PrivateKeyParameters key = new(((ED25519Key)file.Key).PrivateKey);
        using StringWriter text = new();
        using PemWriter writer = new(text);
        writer.WriteObject(phrase.Length == 0
            ? new Pkcs8Generator(key)
            : new Pkcs8Generator(key, PbeWithSha1And3KeyTripleDes) { Password = phrase.ToCharArray(), SecureRandom = new SecureRandom() });
        writer.Writer.Flush();
        return text.ToString();
    }

    public void Dispose() => Directory.Delete(_folder, true);
}
