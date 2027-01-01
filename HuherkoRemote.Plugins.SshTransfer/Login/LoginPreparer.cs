using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>
/// Opens the private key of a login, asking for its passphrase if needed, and finds the keys of the SSH agents. Do not use it
/// on the UI thread.
/// </summary>
/// <param name="warn">Tells the user why something is left out.</param>
internal sealed class LoginPreparer(IPassphrasePrompt prompt, IReadOnlyList<ISshAgent> agents, LoginTexts texts, Action<string> warn)
{
    private const int MaxKeyFile = 256 * 1024;

    /// <exception cref="OperationCanceledException">The user does not want to go on.</exception>
    /// <exception cref="InvalidOperationException">The key cannot be used and there is no password. The message is for the user.</exception>
    public PreparedLogin Prepare(SshLogin login, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IPrivateKeySource? key = null;
        if (login.Key is not null)
        {
            try
            {
                key = Open(login.Key, login.UseAgent, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                string message = string.Format(texts.KeyUnreadable, login.Key.Name, ex is IOException or UnauthorizedAccessException ? ex.Message : texts.NotAKey);
                if (login.Password.Length == 0)
                {
                    throw new InvalidOperationException(message);
                }

                // PuTTY goes on with the password too.
                warn(message);
            }
        }

        // As in PuTTY, a key that was chosen is the only one that is offered. A server counts every key as an attempt.
        IPrivateKeySource[] agentKeys = login.UseAgent && login.Key is null ? FindAgentKeys(cancellationToken) : [];
        return new PreparedLogin(login.User, login.Password, key, agentKeys);
    }

    private IPrivateKeySource Open(LoginKey key, bool useAgent, CancellationToken cancellationToken)
    {
        byte[] content = key.Content ?? ReadFile(key.Path!);
        try
        {
            string text = Encoding.UTF8.GetString(content);
            if (!IsEncrypted(text))
            {
                try
                {
                    return Open(content, null);
                }
                catch (SshPassPhraseNullOrEmptyException)
                {
                    // The format of OpenSSH says only inside that it is encrypted.
                }
            }

            if (useAgent && PuttyPublicKey(text) is { } publicKey && FindAgentKey(publicKey, cancellationToken) is { } agentKey)
            {
                return agentKey;
            }

            for (bool wasWrong = false; ; wasWrong = true)
            {
                string? passphrase = prompt.Ask(key.Name, wasWrong, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (passphrase is null)
                {
                    throw new OperationCanceledException();
                }

                if (passphrase.Length > 0 && TryOpen(content, passphrase) is { } opened)
                {
                    return opened;
                }
            }
        }
        finally
        {
            Array.Clear(content);
        }
    }

    private static PrivateKeyFile Open(byte[] content, string? passphrase)
    {
        if (ReadEd25519InPkcs8(Encoding.UTF8.GetString(content), passphrase) is { } key)
        {
            return new PrivateKeyFile(key);
        }

        using MemoryStream stream = new(content);
        return new PrivateKeyFile(stream, passphrase);
    }

    /// <summary>
    /// SSH.NET 2026.0.1 takes the header inside an Ed25519 key in PKCS#8 format, which 1Password exports, for a part of the key,
    /// and the server then refuses it.
    /// </summary>
    private static ED25519Key? ReadEd25519InPkcs8(string text, string? passphrase)
    {
        if (!PemEncoding.TryFind(text, out PemFields fields))
        {
            return null;
        }

        byte[] data = Convert.FromBase64String(text[fields.Base64Data]);
        AsymmetricKeyParameter? key = text[fields.Label] switch
        {
            "PRIVATE KEY" => PrivateKeyFactory.CreateKey(data),
            "ENCRYPTED PRIVATE KEY" => PrivateKeyFactory.DecryptKey((passphrase ?? string.Empty).ToCharArray(), data),
            _ => null,
        };
        Array.Clear(data);
        return key is Ed25519PrivateKeyParameters ed25519 ? new ED25519Key(ed25519.GetEncoded()) : null;
    }

    private static PrivateKeyFile? TryOpen(byte[] content, string passphrase)
    {
        try
        {
            return Open(content, passphrase);
        }
        catch (Exception)
        {
            // Each format fails in its own way if the passphrase is wrong. The user is asked again.
            return null;
        }
    }

    private static byte[] ReadFile(string path)
    {
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > MaxKeyFile)
        {
            throw new InvalidDataException();
        }

        byte[] content = new byte[file.Length];
        file.ReadExactly(content);
        return content;
    }

    private static bool IsEncrypted(string text) =>
        IsPuttyFile(text) ? !Lines(text).Contains("Encryption: none") : text.Contains("ENCRYPTED", StringComparison.Ordinal);

    private static bool IsPuttyFile(string text) => text.StartsWith("PuTTY-User-Key-File-", StringComparison.Ordinal);

    private static IEnumerable<string> Lines(string text) => text.Split('\n').Select(line => line.TrimEnd('\r'));

    /// <summary>The public half of a PuTTY file is readable without the passphrase.</summary>
    private static byte[]? PuttyPublicKey(string text)
    {
        const string Header = "Public-Lines: ";
        if (!IsPuttyFile(text))
        {
            return null;
        }

        string[] rest = Lines(text).SkipWhile(line => !line.StartsWith(Header, StringComparison.Ordinal)).ToArray();
        if (rest.Length == 0 || !int.TryParse(rest[0].AsSpan(Header.Length), out int count) || count < 0)
        {
            return null;
        }

        string data = string.Concat(rest.Skip(1).Take(count));
        byte[] key = new byte[data.Length];
        return Convert.TryFromBase64String(data, key, out int length) ? key[..length] : null;
    }

    private AgentKeySource? FindAgentKey(byte[] publicKey, CancellationToken cancellationToken)
    {
        foreach (ISshAgent agent in agents)
        {
            if (GetKeys(agent, cancellationToken).Any(key => key.AsSpan().SequenceEqual(publicKey)))
            {
                return AgentKeySource.Create(agent, publicKey, cancellationToken);
            }
        }

        return null;
    }

    private IPrivateKeySource[] FindAgentKeys(CancellationToken cancellationToken)
    {
        List<byte[]> known = [];
        List<IPrivateKeySource> sources = [];
        foreach (ISshAgent agent in agents)
        {
            foreach (byte[] key in GetKeys(agent, cancellationToken))
            {
                if (!known.Exists(other => other.AsSpan().SequenceEqual(key)) && AgentKeySource.Create(agent, key, cancellationToken) is { } source)
                {
                    known.Add(key);
                    sources.Add(source);
                }
            }
        }

        return [.. sources];
    }

    private IReadOnlyList<byte[]> GetKeys(ISshAgent agent, CancellationToken cancellationToken)
    {
        try
        {
            return agent.GetKeys(cancellationToken);
        }
        catch (SshAgentException ex)
        {
            warn(ex.Message);
            return [];
        }
    }
}
